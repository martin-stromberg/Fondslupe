using Fondslupe.Tests.Security;
using Fondslupe.Web.Adapters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fondslupe.Tests.Adapters;

/// <summary>
/// AK 6.6 wireability proof: the adapter execution path is composed by the real production
/// dependency-injection root and can be triggered headlessly (no UI) through the single egress
/// gateway seam — here substituted by a fixture testdouble, exactly as step 7 will substitute nothing
/// but merely activate the scheduling seam.
/// </summary>
public sealed class AdapterHostWireabilityTests
{
    [Fact]
    public async Task ProductionCompositionRoot_ResolvesAndExecutesHeadlessRetrieval()
    {
        using var host = UpdateApiTestHost.Create(configureAdditionalServices: services =>
        {
            // Controlled time inside the freshness window of the recorded fixture (reference date 2026-12-09).
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(new Holdings.ControlledTimeProvider(new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero)));
            services.RemoveAll<IIssuerEgressGateway>();
            services.AddSingleton<IIssuerEgressGateway>(CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile));
        });

        var service = host.Factory.Services.GetRequiredService<IssuerAdapterRetrievalService>();
        var resolver = host.Factory.Services.GetRequiredService<IssuerAdapterResolver>();
        var descriptions = resolver.DescribeAdapters();
        Assert.Contains(descriptions, description => description.AdapterName == "hsbc-xls-holdings");

        var result = await service.RetrieveOnceAsync(HsbcHoldingsAdapter.VerificationIsin);

        Assert.Equal(AdapterRetrievalOutcome.Imported, result.Outcome);
        Assert.NotNull(result.SnapshotId);

        var snapshots = host.Factory.Services.GetRequiredService<Fondslupe.Web.Holdings.HoldingsSnapshotService>();
        var stored = snapshots.GetLatestValidSnapshot(HsbcHoldingsAdapter.VerificationIsin);
        Assert.NotNull(stored);
        Assert.Equal(1290, stored!.Positions.Count);
        Assert.Equal(new DateOnly(2026, 12, 9), stored.IssuerReferenceDate);
    }

    [Fact]
    public void ProductionCompositionRoot_RegistersExactlyOneEgressGatewayImplementation()
    {
        using var host = UpdateApiTestHost.Create();

        var gateway = host.Factory.Services.GetRequiredService<IIssuerEgressGateway>();

        var proxy = Assert.IsType<IssuerEgressGatewayProxy>(gateway);

        var service = host.Factory.Services.GetRequiredService<IssuerAdapterRetrievalService>();
        var serviceGatewayField = typeof(IssuerAdapterRetrievalService).GetField(
            "_gateway",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(serviceGatewayField);
        Assert.Same(proxy, serviceGatewayField!.GetValue(service));
    }

    [Fact]
    public async Task AdapterFacingGatewayProxy_CannotBeDisposedThroughAnyCastFormAndInnerGatewaySurvives()
    {
        var inner = new DisposableCountingGateway();
        IIssuerEgressGateway adapterFacingGateway = new IssuerEgressGatewayProxy(inner);

        Assert.False(adapterFacingGateway is IDisposable);
        Assert.Null(adapterFacingGateway as IDisposable);
        Assert.Throws<InvalidCastException>(() => ((IDisposable)adapterFacingGateway).Dispose());
        Assert.Throws<InvalidCastException>(() => LaunderedGenericCast<IDisposable>(adapterFacingGateway).Dispose());
        Assert.False(adapterFacingGateway is IAsyncDisposable);
        Assert.Null(adapterFacingGateway as IAsyncDisposable);
        Assert.Throws<InvalidCastException>(() => GenericCast<IAsyncDisposable>(adapterFacingGateway).DisposeAsync());

        var response = await adapterFacingGateway.GetAsync(new Uri("urn:fixture:proxy-boundary"));
        Assert.Equal(200, response.StatusCode);
        Assert.Equal(1, inner.CallCount);
        Assert.False(inner.Disposed);

        static T LaunderedGenericCast<T>(object value)
            where T : class, IDisposable
            => (T)value;

        static T GenericCast<T>(object value)
            where T : class
            => (T)value;
    }

    [Fact]
    public void IssuerEgressGatewayContract_NeverInheritsDisposalOwnership()
    {
        Assert.DoesNotContain(typeof(IDisposable), typeof(IIssuerEgressGateway).GetInterfaces());
        Assert.DoesNotContain(typeof(IAsyncDisposable), typeof(IIssuerEgressGateway).GetInterfaces());
        Assert.False(typeof(IDisposable).IsAssignableFrom(typeof(IssuerEgressGatewayProxy)));
        Assert.False(typeof(IAsyncDisposable).IsAssignableFrom(typeof(IssuerEgressGatewayProxy)));
    }

    private sealed class DisposableCountingGateway : IIssuerEgressGateway, IDisposable
    {
        public int CallCount { get; private set; }

        public bool Disposed { get; private set; }

        public Task<IssuerEgressResponse> GetAsync(Uri url, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(new IssuerEgressResponse(200, Array.Empty<byte>(), null));
        }

        public void Dispose() => Disposed = true;
    }

}
