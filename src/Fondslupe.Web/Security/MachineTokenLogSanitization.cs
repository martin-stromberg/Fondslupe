using System.Collections;
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Fondslupe.Web.Security;

/// <summary>
/// Installs the sink-side machine-token sanitizer for the application logging pipeline.
/// <para>
/// AK 3.1 is a positional guarantee: regardless of whether a token-shaped string enters through the raw URL path,
/// a cross-category log scope, an exception text, structured state, or a future framework channel that uses
/// <see cref="ILogger"/>, it must not leave the process through a log provider. Source-side category filtering cannot
/// prove that guarantee because scopes are shared across categories and because future categories cannot be inventoried
/// reliably. This class therefore decorates the single dependency-injected <see cref="ILoggerFactory"/> and every logger
/// it creates. Before an entry or scope enters the stock composite logger — and therefore before any provider-specific
/// formatter can render it — message output, structured state values and exception text are masked with the exact token
/// shape implemented by <see cref="MachineTokenShape"/>.
/// </para>
/// <para>
/// The stock <see cref="LoggerFactory"/> is intentionally not registered as a public service. It is created through
/// <see cref="ActivatorUtilities.CreateInstance{T}(IServiceProvider, object[])"/> so constructor selection, provider
/// dispatch, filter rules, provider aliases and reload behavior remain the framework's own behavior, but neither
/// <c>ILoggerFactory</c> enumeration resolution nor concrete <c>LoggerFactory</c> resolution exposes an unsanitized
/// factory. Factories manually constructed outside the container are outside the dependency-injection boundary by
/// definition and are documented as a residual boundary rather than hidden behind a false totality claim.
/// </para>
/// </summary>
internal static class MachineTokenLogSanitization
{
    /// <summary>
    /// Replaces the stock factory registration with exactly one sanitizing <see cref="ILoggerFactory"/> service.
    /// Existing registrations are removed rather than merely shadowed, so <c>IEnumerable&lt;ILoggerFactory&gt;</c>
    /// contains no unwrapped stock instance.
    /// </summary>
    /// <param name="services">The application's service collection before the host is built.</param>
    public static void ApplyTo(IServiceCollection services)
    {
        services.RemoveAll<ILoggerFactory>();
        services.RemoveAll<LoggerFactory>();
        services.RemoveAll<IExternalScopeProvider>();
        services.AddSingleton<IExternalScopeProvider, SanitizingExternalScopeProvider>();
        services.AddSingleton<StockLoggerFactoryHolder>(serviceProvider =>
            new StockLoggerFactoryHolder(ActivatorUtilities.CreateInstance<LoggerFactory>(serviceProvider)));
        services.AddSingleton<ILoggerFactory>(serviceProvider =>
            new SanitizingLoggerFactory(serviceProvider.GetRequiredService<StockLoggerFactoryHolder>().Factory));
    }

    /// <summary>
    /// Owning holder for the concrete stock factory. Keeping the concrete instance behind this private holder gives
    /// the container a deterministic disposal owner without making the unwrapped factory itself resolvable.
    /// </summary>
    private sealed class StockLoggerFactoryHolder(LoggerFactory factory) : IDisposable
    {
        public LoggerFactory Factory { get; } = factory;

        public void Dispose() => Factory.Dispose();
    }

    /// <summary>
    /// Factory decorator. Provider addition is delegated to the stock factory; every logger returned to application,
    /// framework, or library code is sanitized before the stock composite logger can fan the entry out to providers.
    /// Because sanitization happens outside that composite logger, providers added later cannot bypass it either.
    /// </summary>
    private sealed class SanitizingLoggerFactory(ILoggerFactory inner) : ILoggerFactory
    {
        public ILogger CreateLogger(string categoryName) => new SanitizingLogger(inner.CreateLogger(categoryName));

        public void AddProvider(ILoggerProvider provider) => inner.AddProvider(provider);

        public void Dispose()
        {
            // The private holder registered in the container owns disposal of the concrete inner factory.
        }
    }


    /// <summary>
    /// Scope-provider replacement with the same externally visible behavior as the framework's internal
    /// LoggerFactoryScopeProvider, plus final sanitization at scope enumeration time. Enumeration-time
    /// sanitization is essential because activity trace context, activity tags and baggage are synthesized
    /// inside the logging infrastructure and never pass through ILogger.BeginScope. The implementation mirrors
    /// the .NET 10 scope ordering: activity fields first, then tag/baggage scopes, then explicitly pushed scopes.
    /// </summary>
    private sealed class SanitizingExternalScopeProvider : IExternalScopeProvider
    {
        private const string ActivityLogScopePropertyKey = "Fondslupe.SanitizedActivityLogScope";
        private const string ActivityBaggageScopePropertyKey = "Fondslupe.SanitizedActivityBaggageLogScope";
        private readonly AsyncLocal<Scope?> _currentScope = new();
        private readonly ActivityTrackingOptions _activityTrackingOptions;

        public SanitizingExternalScopeProvider(IOptions<LoggerFactoryOptions> options)
        {
            _activityTrackingOptions = options.Value.ActivityTrackingOptions;
        }

        public IDisposable Push(object? state)
        {
            var parent = _currentScope.Value;
            var newScope = new Scope(this, state is null ? null : LogValueSanitizer.SanitizeNonNull(state), parent);
            _currentScope.Value = newScope;
            return newScope;
        }

        public void ForEachScope<TState>(Action<object?, TState> callback, TState state)
        {
            if (_activityTrackingOptions != ActivityTrackingOptions.None && Activity.Current is { } activity)
            {
                var activityScope = activity.GetCustomProperty(ActivityLogScopePropertyKey) as ActivityLogScope;
                if (activityScope is null)
                {
                    activityScope = new ActivityLogScope(activity, _activityTrackingOptions);
                    activity.SetCustomProperty(ActivityLogScopePropertyKey, activityScope);
                }

                EmitSanitized(activityScope, callback, state);

                if ((_activityTrackingOptions & ActivityTrackingOptions.Tags) != 0
                    && activity.TagObjects.GetEnumerator().MoveNext())
                {
                    EmitSanitized(activity.TagObjects, callback, state);
                }

                if ((_activityTrackingOptions & ActivityTrackingOptions.Baggage) != 0)
                {
                    var baggage = activity.Baggage;
                    if (baggage.GetEnumerator().MoveNext())
                    {
                        var baggageScope = activity.GetCustomProperty(ActivityBaggageScopePropertyKey) as ActivityBaggageLogScope;
                        if (baggageScope is null)
                        {
                            baggageScope = new ActivityBaggageLogScope(baggage);
                            activity.SetCustomProperty(ActivityBaggageScopePropertyKey, baggageScope);
                        }

                        EmitSanitized(baggageScope, callback, state);
                    }
                }
            }

            Report(_currentScope.Value);

            void Report(Scope? current)
            {
                if (current is null)
                {
                    return;
                }

                Report(current.Parent);
                EmitSanitized(current.State, callback, state);
            }
        }

        private static void EmitSanitized<TState>(object? scope, Action<object?, TState> callback, TState state)
            => callback(scope is null ? null : LogValueSanitizer.SanitizeNonNull(scope), state);

        private sealed class Scope(SanitizingExternalScopeProvider provider, object? state, Scope? parent) : IDisposable
        {
            private bool _isDisposed;

            public Scope? Parent { get; } = parent;
            public object? State { get; } = state;

            public void Dispose()
            {
                if (!_isDisposed)
                {
                    provider._currentScope.Value = Parent;
                    _isDisposed = true;
                }
            }
        }

        private sealed class ActivityLogScope : IReadOnlyList<KeyValuePair<string, object?>>
        {
            private const int MaxItems = 5;
            private readonly KeyValuePair<string, object?>[] _items = new KeyValuePair<string, object?>[MaxItems];
            private string? _cachedToString;

            public ActivityLogScope(Activity activity, ActivityTrackingOptions options)
            {
                var count = 0;
                if ((options & ActivityTrackingOptions.SpanId) != 0)
                {
                    _items[count++] = new KeyValuePair<string, object?>("SpanId", GetSpanId(activity));
                }

                if ((options & ActivityTrackingOptions.TraceId) != 0)
                {
                    _items[count++] = new KeyValuePair<string, object?>("TraceId", GetTraceId(activity));
                }

                if ((options & ActivityTrackingOptions.ParentId) != 0)
                {
                    _items[count++] = new KeyValuePair<string, object?>("ParentId", GetParentId(activity));
                }

                if ((options & ActivityTrackingOptions.TraceState) != 0)
                {
                    _items[count++] = new KeyValuePair<string, object?>("TraceState", activity.TraceStateString);
                }

                if ((options & ActivityTrackingOptions.TraceFlags) != 0)
                {
                    _items[count++] = new KeyValuePair<string, object?>("TraceFlags", activity.ActivityTraceFlags);
                }

                Count = count;
            }

            public int Count { get; }

            public KeyValuePair<string, object?> this[int index]
            {
                get
                {
                    if (index >= Count)
                    {
                        throw new ArgumentOutOfRangeException(nameof(index));
                    }

                    return _items[index];
                }
            }

            public override string ToString()
            {
                if (_cachedToString is not null)
                {
                    return _cachedToString;
                }

                var builder = new StringBuilder();
                for (var index = 0; index < Count; index++)
                {
                    if (index > 0)
                    {
                        builder.Append(", ");
                    }

                    builder.Append(_items[index].Key).Append(':').Append(_items[index].Value);
                }

                _cachedToString = builder.ToString();
                return _cachedToString;
            }

            public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
            {
                for (var index = 0; index < Count; index++)
                {
                    yield return this[index];
                }
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private sealed class ActivityBaggageLogScope(IEnumerable<KeyValuePair<string, string?>> items)
            : IEnumerable<KeyValuePair<string, object?>>
        {
            public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
            {
                foreach (var item in items)
                {
                    yield return new KeyValuePair<string, object?>(item.Key, item.Value);
                }
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            public override string ToString()
                => string.Join(", ", items.Select(item => item.Key + ":" + item.Value));
        }

        private static string GetSpanId(Activity activity)
            => activity.IdFormat switch
            {
                ActivityIdFormat.Hierarchical => activity.Id,
                ActivityIdFormat.W3C => activity.SpanId.ToHexString(),
                _ => null,
            } ?? string.Empty;

        private static string GetTraceId(Activity activity)
            => activity.IdFormat switch
            {
                ActivityIdFormat.Hierarchical => activity.RootId,
                ActivityIdFormat.W3C => activity.TraceId.ToHexString(),
                _ => null,
            } ?? string.Empty;

        private static string GetParentId(Activity activity)
            => activity.IdFormat switch
            {
                ActivityIdFormat.Hierarchical => activity.ParentId,
                ActivityIdFormat.W3C => activity.ParentSpanId.ToHexString(),
                _ => null,
            } ?? string.Empty;
    }

    /// <summary>
    /// Sanitizing logger boundary. The formatter delegate is evaluated lazily inside the inner logging pipeline, as in
    /// stock logging, but its result is masked before any provider can write it. Independently, the state object itself
    /// is replaced by a sanitized representation because structured providers may inspect state instead of invoking the
    /// formatter. Exceptions are replaced by an exception facade whose rendered diagnostic text is masked.
    /// </summary>
    private sealed class SanitizingLogger(ILogger inner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => inner.BeginScope(LogValueSanitizer.SanitizeNonNull(state));

        public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if (!inner.IsEnabled(logLevel))
            {
                return;
            }

            var sanitizedState = LogValueSanitizer.SanitizeNullable(state);
            var sanitizedException = exception is null ? null : new SanitizedException(exception);
            inner.Log(
                logLevel,
                eventId,
                sanitizedState,
                sanitizedException,
                (_, _) => formatter(state, exception) is { } formatted ? MachineTokenShape.Mask(formatted) : null!);
        }
    }

    /// <summary>
    /// Exception facade. Providers generally render <see cref="Exception.ToString"/>; the facade preserves the complete
    /// original diagnostic rendering in masked form while preventing unstructured access to the original exception object.
    /// </summary>
    private sealed class SanitizedException : Exception
    {
        private readonly string _sanitizedText;
        private readonly string? _sanitizedStackTrace;

        public SanitizedException(Exception original)
            : base(MachineTokenShape.Mask(original.Message))
        {
            _sanitizedText = MachineTokenShape.Mask(original.ToString());
            _sanitizedStackTrace = original.StackTrace is null ? null : MachineTokenShape.Mask(original.StackTrace);
        }

        public override string? StackTrace => _sanitizedStackTrace;

        public override string ToString() => _sanitizedText;
    }

    /// <summary>
    /// Converts log states and scopes into representations whose textual and structured forms cannot expose a token.
    /// Primitive scalar values remain untouched. Strings are masked directly. Key/value structured state keeps its key/value
    /// shape for structured providers while every key and value is sanitized recursively; its <see cref="object.ToString"/>
    /// remains the masked rendering of the original state, which is what console scope formatting primarily consumes.
    /// Other objects are hidden behind a facade whose string rendering is masked. That facade intentionally sacrifices
    /// provider-specific reflection into arbitrary object graphs in favor of the positional secret guarantee.
    /// </summary>
    private interface ISanitizedLogValue;

    private static class LogValueSanitizer
    {
        private const int MaximumStructuredDepth = 8;

        public static object? SanitizeNullable(object? value)
            => value is null ? null : SanitizeNonNull(value);

        public static object SanitizeNonNull(object value) => SanitizeValue(value, depth: 0);

        private static object SanitizeValue(object value, int depth)
        {
            if (value is ISanitizedLogValue)
            {
                return value;
            }

            if (value is string text)
            {
                return MachineTokenShape.Mask(text);
            }

            if (value is Exception exception)
            {
                return new SanitizedException(exception);
            }

            if (IsScalar(value))
            {
                return value;
            }

            if (depth < MaximumStructuredDepth && value is IEnumerable<KeyValuePair<string, object?>> structured)
            {
                var items = new List<KeyValuePair<string, object?>>();
                foreach (var item in structured)
                {
                    items.Add(new KeyValuePair<string, object?>(
                        MachineTokenShape.Mask(item.Key),
                        item.Value is null ? null : SanitizeValue(item.Value, depth + 1)));
                }

                return new SanitizedStructuredValue(value, items);
            }

            return new SanitizedObject(value);
        }

        private static bool IsScalar(object value)
        {
            if (value is bool or byte or sbyte or char or short or ushort or int or uint or long or ulong
                or float or double or decimal or DateTime or DateTimeOffset or DateOnly or TimeOnly or TimeSpan or Guid)
            {
                return true;
            }

            return value.GetType().IsEnum;
        }
    }

    /// <summary>
    /// Structured state facade preserving key/value enumeration while masking both the whole-object rendering and every item.
    /// The whole-object rendering matters for simple console scopes; the item enumeration matters for JSON and structured providers.
    /// </summary>
    private sealed class SanitizedStructuredValue(
        object original,
        IReadOnlyList<KeyValuePair<string, object?>> items)
        : IReadOnlyList<KeyValuePair<string, object?>>, ISanitizedLogValue
    {
        public int Count => items.Count;

        public KeyValuePair<string, object?> this[int index] => items[index];

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => items.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public override string ToString() => SafeMaskedToString(original);
    }

    /// <summary>Facade for non-scalar objects whose provider-specific serialization shape cannot be trusted.</summary>
    private sealed class SanitizedObject(object original) : ISanitizedLogValue
    {
        public override string ToString() => SafeMaskedToString(original);
    }

    private static string SafeMaskedToString(object value)
    {
        try
        {
            return MachineTokenShape.Mask(value.ToString() ?? string.Empty);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return value.GetType().FullName ?? "unprintable log value";
        }
    }
}
