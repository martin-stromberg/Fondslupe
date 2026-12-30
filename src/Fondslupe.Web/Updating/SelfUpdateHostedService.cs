namespace Fondslupe.Web.Updating;

/// <summary>Background service that only emits configured automatic impulses; orchestration itself remains centralized.</summary>
public sealed class SelfUpdateHostedService : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);
    private readonly SelfUpdateCoordinator _coordinator;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SelfUpdateHostedService> _logger;

    /// <summary>Initializes the hosted service.</summary>
    public SelfUpdateHostedService(
        SelfUpdateCoordinator coordinator,
        TimeProvider timeProvider,
        ILogger<SelfUpdateHostedService> logger)
    {
        _coordinator = coordinator;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _coordinator.EvaluateAndRunAsync(_timeProvider.GetUtcNow(), stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Automatic self-update evaluation failed; the next regular impulse remains scheduled.");
            }

            await Task.Delay(PollInterval, _timeProvider, stoppingToken);
        }
    }
}
