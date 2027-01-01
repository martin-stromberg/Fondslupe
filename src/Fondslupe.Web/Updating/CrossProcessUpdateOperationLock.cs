using System.Diagnostics;
using System.Text.Json;

// Fondslupe's supported service hosts for this update path are Windows and Linux. FileStream.Lock is
// unavailable only on macOS, which is outside the deployment matrix guarded by the script generator.
#pragma warning disable CA1416

namespace Fondslupe.Web.Updating;

/// <summary>
/// Application-owned cross-process operation mutex stored in the update workspace. It closes the gap before
/// msTools creates its installation lock: two application processes cannot enter check/download/apply chains at once.
/// The mutex is an operating-system file lock rather than mere file existence, so a stopped or killed update process
/// cannot leave a stale application mutex behind; the payload is diagnostic evidence for operators.
/// </summary>
public sealed class CrossProcessUpdateOperationLock : IDisposable
{
    /// <summary>File name of the application-level cross-process operation lock.</summary>
    public const string FileName = "fondslupe-update-operation.lock";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly object ProcessRegistryGate = new();
    private static readonly HashSet<string> ProcessHeldPaths = new(GetPathComparer());
    private readonly FileStream _stream;
    private readonly string _normalizedPath;
    private bool _disposed;

    private CrossProcessUpdateOperationLock(FileStream stream, string normalizedPath)
    {
        _stream = stream;
        _normalizedPath = normalizedPath;
    }

    private static StringComparer GetPathComparer() => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    /// <summary>Gets the lock path for a workspace.</summary>
    public static string GetPath(string workspaceRoot) => Path.Combine(workspaceRoot, FileName);

    /// <summary>Attempts to acquire the operating-system file lock. Returns null while another process holds it.</summary>
    public static async Task<CrossProcessUpdateOperationLock?> TryAcquireAsync(
        string workspaceRoot,
        UpdateOperationKind operation,
        UpdateTriggerKind trigger,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(workspaceRoot);
        var path = GetPath(workspaceRoot);
        var normalizedPath = Path.GetFullPath(path);
        lock (ProcessRegistryGate)
        {
            // fcntl-style Unix locks are process-owned and therefore cannot distinguish two holders inside one
            // process. This application-level reservation makes the regression deterministic on both Windows and
            // Linux; the operating-system lock below remains the real cross-process mutex.
            if (!ProcessHeldPaths.Add(normalizedPath))
            {
                return null;
            }
        }

        FileStream? stream = null;
        var acquired = false;
        try
        {
            stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
            if (stream.Length == 0)
            {
                // Locking a one-byte range is portable for the Windows and Linux target hosts. The byte itself is
                // overwritten only in the sense that the diagnostic payload follows after successful acquisition.
                stream.WriteByte(0);
                stream.Flush();
            }

            try
            {
                stream.Lock(0, 1);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }

            var processStartTimeUtc = DateTimeOffset.MinValue;
            try
            {
                processStartTimeUtc = new DateTimeOffset(Process.GetCurrentProcess().StartTime.ToUniversalTime());
            }
            catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception)
            {
                // The process start time is diagnostic only; the operating-system lock is the actual mutex.
            }

            var payload = JsonSerializer.Serialize(new LockPayload(
                operation.ToString(),
                trigger.ToString(),
                Environment.ProcessId,
                processStartTimeUtc.Ticks,
                DateTimeOffset.UtcNow), JsonOptions);
            stream.SetLength(1);
            stream.Position = 0;
            var payloadBytes = System.Text.Encoding.UTF8.GetBytes(payload + Environment.NewLine);
            await stream.WriteAsync(payloadBytes, cancellationToken);
            await stream.FlushAsync(cancellationToken);
            acquired = true;
            return new CrossProcessUpdateOperationLock(stream, normalizedPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            if (!acquired)
            {
                stream?.Dispose();
                ReleaseProcessReservation(normalizedPath);
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            if (_stream.CanSeek)
            {
                _stream.Unlock(0, 1);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // Disposing the stream below releases the operating-system lock as the final safety net.
        }
        finally
        {
            _stream.Dispose();
            ReleaseProcessReservation(_normalizedPath);
        }
    }

    private static void ReleaseProcessReservation(string normalizedPath)
    {
        lock (ProcessRegistryGate)
        {
            ProcessHeldPaths.Remove(normalizedPath);
        }
    }

    private sealed record LockPayload(
        string Operation,
        string Trigger,
        int ProcessId,
        long ProcessStartTimeUtcTicks,
        DateTimeOffset CreatedAtUtc);
}
