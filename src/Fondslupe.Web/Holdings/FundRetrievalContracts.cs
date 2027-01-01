using System.Threading.Channels;
using Fondslupe.Web.Adapters;
using Microsoft.Data.Sqlite;

namespace Fondslupe.Web.Holdings;

/// <summary>
/// Trigger boundary for lazy initial retrieval. Implementations persist exactly one deduplicated
/// job for a normalized ISIN and return the durable scheduling fact without performing issuer
/// retrieval inline in the HTTP request.
/// </summary>
public interface IFundInitialRetrievalScheduler
{
    /// <summary>Schedules or returns the single durable initial-retrieval job for a normalized ISIN.</summary>
    /// <param name="normalizedIsin">The canonical uppercase ISIN.</param>
    FundInitialRetrievalScheduleResult ScheduleInitialRetrieval(string normalizedIsin);
}

/// <summary>
/// Production lazy-retrieval scheduler. Scheduling is durable-first: the job row exists before the
/// in-process worker is signalled, therefore a process stop can never leave registration without
/// recoverable work. The channel is only a wake-up hint; it is never the source of truth.
/// </summary>
public sealed class FundInitialRetrievalScheduler : IFundInitialRetrievalScheduler
{
    private readonly FundInitialRetrievalJobStore _jobs;
    private readonly Channel<byte> _wakeups = Channel.CreateBounded<byte>(new BoundedChannelOptions(1)
    {
        SingleReader = true,
        SingleWriter = false,
        FullMode = BoundedChannelFullMode.DropWrite,
    });

    /// <summary>Initializes the scheduler.</summary>
    public FundInitialRetrievalScheduler(FundInitialRetrievalJobStore jobs)
    {
        _jobs = jobs;
    }

    /// <inheritdoc />
    public FundInitialRetrievalScheduleResult ScheduleInitialRetrieval(string normalizedIsin)
    {
        var result = _jobs.EnsureJob(normalizedIsin);
        _wakeups.Writer.TryWrite(0);
        return result;
    }

    /// <summary>Waits for one worker wake-up hint and consumes it.</summary>
    internal async Task WaitForWakeupAsync(CancellationToken cancellationToken)
    {
        while (!await _wakeups.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
        {
        }

        while (_wakeups.Reader.TryRead(out _))
        {
        }
    }
}

/// <summary>
/// Single serialized background worker for initial retrievals. It recovers interrupted running
/// jobs at startup, backfills pre-lazy registrations exactly once through the durable unique key,
/// then executes queued jobs one at a time. The worker never creates additional issuer parallel
/// work; retries are exclusively the durable, time-delayed and attempts-bounded policy transitions
/// of the single job row, never an implicit per-request retry.
/// </summary>
public sealed class InitialFundRetrievalHostedService : BackgroundService
{
    private readonly FundInitialRetrievalJobStore _jobs;
    private readonly FundInitialRetrievalScheduler _scheduler;
    private readonly HoldingsSnapshotService _snapshots;
    private readonly IssuerAdapterRetrievalService _retrieval;
    private readonly InitialRetrievalOptions _options;
    private readonly ILogger<InitialFundRetrievalHostedService> _logger;

    /// <summary>Initializes the serialized initial-retrieval worker.</summary>
    public InitialFundRetrievalHostedService(
        FundInitialRetrievalJobStore jobs,
        FundInitialRetrievalScheduler scheduler,
        HoldingsSnapshotService snapshots,
        IssuerAdapterRetrievalService retrieval,
        InitialRetrievalOptions options,
        ILogger<InitialFundRetrievalHostedService> logger)
    {
        _jobs = jobs;
        _scheduler = scheduler;
        _snapshots = snapshots;
        _retrieval = retrieval;
        _options = options;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Recovery/backfill/due re-arming are local database transitions and deliberately run even
        // when execution is paused: a newly serving host must neither report a stale durable running
        // row as if the crashed worker were still executing nor hide durable queue facts. The disabled
        // option only pauses issuer execution below; it never deletes or falsifies queue facts.
        try
        {
            RunStartupTransitions();
        }
        catch (SqliteException exception) when (IsTransientPersistenceFailure(exception))
        {
            // A transiently locked database at process start must not stop the host: every startup
            // transition is idempotent and is retried by the resilient worker loop below.
            _logger.LogWarning(exception, "Initial fund retrieval startup transitions hit a transiently locked database; the worker loop retries them.");
        }

        if (!_options.Enabled)
        {
            _logger.LogInformation("Initial fund retrieval execution is disabled by configuration; durable jobs remain queued.");
            return;
        }

        // BackgroundService.StartAsync observes the ExecuteAsync task. Without this first
        // asynchronous yield, a restart with queued/backfilled jobs could run the synchronous
        // bounded gateway work inside application startup and block the host before it begins
        // serving requests. Yielding once moves retrieval onto the worker continuation while
        // the durable database state remains the only source of truth.
        await Task.Yield();

        while (!stoppingToken.IsCancellationRequested)
        {
            bool waitForNextPoll;
            try
            {
                waitForNextPoll = await RunWorkerIterationAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (SqliteException exception) when (IsTransientPersistenceFailure(exception))
            {
                // Transient persistence failure (SQLITE_BUSY/SQLITE_LOCKED beyond the busy timeout):
                // no retry loop inside the poll cycle, because the 30-second busy timeout already is
                // the inline waiting budget and the durable job row cannot be lost. The iteration is
                // deferred to the next regular poll; any job row orphaned in the running state by the
                // interrupted transition is recovered at the top of that next iteration. The host
                // process stays stable instead of being stopped by an unhandled BackgroundService
                // exception.
                _logger.LogWarning(exception, "Initial fund retrieval hit a transient database lock; the iteration is deferred to the next poll cycle.");
                waitForNextPoll = true;
            }

            if (!waitForNextPoll)
            {
                continue;
            }

            try
            {
                await WaitForWakeupOrDueScanAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private void RunStartupTransitions()
    {
        var recovered = _jobs.RecoverInterruptedJobs();
        var backfilled = _jobs.EnqueueMissingJobsForRegisteredFunds();
        var rearmedAtStartup = _jobs.RearmDueFailedJobs();
        if (recovered > 0 || backfilled > 0 || rearmedAtStartup > 0)
        {
            _logger.LogInformation(
                "Initial fund retrieval startup recovered {RecoveredJobs} interrupted jobs, backfilled {BackfilledJobs} pre-existing registrations and re-armed {RearmedJobs} due failed jobs.",
                recovered,
                backfilled,
                rearmedAtStartup);
        }
    }

    /// <summary>
    /// Executes one serialized worker iteration and returns true when the loop should wait for the
    /// next wakeup/poll deadline, false when work was performed and the next iteration may start
    /// immediately. Recovery runs at the top of every iteration, not only at startup: this worker is
    /// the single serialized executor, therefore any durable running row observed between iterations
    /// is necessarily orphaned — including rows orphaned by a transient persistence failure that
    /// interrupted the previous transition — and must re-enter the bounded interruption policy
    /// instead of hanging until the next process restart.
    /// </summary>
    private async Task<bool> RunWorkerIterationAsync(CancellationToken stoppingToken)
    {
        var recovered = _jobs.RecoverInterruptedJobs();
        if (recovered > 0)
        {
            _logger.LogInformation("Initial fund retrieval recovered {RecoveredJobs} orphaned interrupted jobs.", recovered);
        }

        var rearmed = _jobs.RearmDueFailedJobs();
        if (rearmed > 0)
        {
            _logger.LogInformation("Initial fund retrieval re-armed {RearmedJobs} failed jobs whose controlled backoff had elapsed.", rearmed);
        }

        var job = _jobs.ClaimNextQueued();
        if (job is null)
        {
            return true;
        }

        if (_snapshots.GetLatestValidSnapshot(job.Isin) is not null)
        {
            // Crash window or independent import: the durable job may still be queued/running,
            // but the factual initial-retrieval goal already exists. Closing the job without a
            // second issuer request avoids an avoidable duplicate network call.
            _jobs.MarkSucceeded(job.Id, null);
            _logger.LogInformation("Initial retrieval job {JobId} for {FundIsin} was closed because a valid snapshot already existed.", job.Id, job.Isin);
            return false;
        }

        await ExecuteJobAsync(job, stoppingToken).ConfigureAwait(false);
        return false;
    }

    private static bool IsTransientPersistenceFailure(SqliteException exception)
        => exception.SqliteErrorCode is 5 or 6;

    private async Task WaitForWakeupOrDueScanAsync(CancellationToken stoppingToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(_options.DueJobPollInterval);
        try
        {
            await _scheduler.WaitForWakeupAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            // The poll deadline is intentionally reached even without a producer wakeup: delayed
            // crash recoveries and failed-job retry timestamps are database facts and must become
            // due without requiring any further API request.
        }
    }

    private async Task ExecuteJobAsync(FundInitialRetrievalJob job, CancellationToken stoppingToken)
    {
        AdapterRetrievalResult result;
        try
        {
            result = await _retrieval.RetrieveOnceAsync(job.Isin, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _jobs.RequeueRunning(job.Id);
            _logger.LogInformation("Initial retrieval job {JobId} for {FundIsin} was requeued during host shutdown.", job.Id, job.Isin);
            return;
        }
        catch (OperationCanceledException)
        {
            _jobs.MarkFailed(job.Id, "retrieval-cancelled", "The initial retrieval was cancelled before a validated snapshot existed.", null);
            return;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Initial retrieval job {JobId} for {FundIsin} failed outside the controlled adapter boundary.", job.Id, job.Isin);
            _jobs.MarkFailed(job.Id, "unexpected-retrieval-error", "The initial retrieval failed unexpectedly before a validated snapshot existed.", null);
            return;
        }

        switch (result.Outcome)
        {
            case AdapterRetrievalOutcome.Imported:
                _jobs.MarkSucceeded(job.Id, result.AdapterName);
                _logger.LogInformation("Initial retrieval job {JobId} for {FundIsin} succeeded with snapshot {SnapshotId}.", job.Id, job.Isin, result.SnapshotId);
                break;
            case AdapterRetrievalOutcome.Unsupported:
                _jobs.MarkUnsupported(job.Id, result.ErrorCode ?? "no-adapter-for-issuer");
                break;
            case AdapterRetrievalOutcome.ValidationRejected:
            case AdapterRetrievalOutcome.AdapterFailed:
            case AdapterRetrievalOutcome.InvalidIsin:
                _jobs.MarkFailed(job.Id, result.ErrorCode ?? "unknown-retrieval-failure", result.Message, result.AdapterName);
                break;
        }
    }
}
