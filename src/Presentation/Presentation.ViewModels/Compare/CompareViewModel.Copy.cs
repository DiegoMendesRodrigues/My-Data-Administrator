using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Compare;

// The copy of the rows between two connections: analysis, question, copy and its result.
public sealed partial class CompareViewModel
{
    private void ForgetCopy()
    {
        PendingCopy = null;
        Summary.Clear();
        OnPropertyChanged(nameof(HasSummary));
        OnPropertyChanged(nameof(ShowReplaceOption));
        CopyDataCommand.NotifyCanExecuteChanged();
    }

    private bool CanCopyData() => !IsBusy && PendingCopy is null && ShowReplaceOption;

    /// <summary>Analyses the copy of the rows of the desired connection into the current one and asks to confirm it.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyData))]
    private Task CopyDataAsync() => OfferCopyAsync(afterApply: false);

    // One copy: the two sides stay the ones it was asked for, whatever session each of them has at the moment.
    private sealed record CopyJob(CompareSource Source, CompareSource Target, bool Replace, string Databases)
    {
        public CompareSource[] Sides => [Source, Target];

        public CopyDatabaseRequest Request(string? token) => new(Source.SessionId, Target.SessionId, token, Replace);
    }

    private CopyJob? NewJob(CompareSource? source, CompareSource? target, string? databases = null) =>
        source is { IsConnection: true } && target is { IsConnection: true } && source != target
            ? new CopyJob(source, target, ReplaceTarget, databases ?? DatabasesOf(source, target))
            : null;

    // Analyses the copy and, when nothing has to be asked, runs it. Every way out leaves a result in the status line.
    private async Task OfferCopyAsync(bool afterApply, string? databases = null)
    {
        // The page may change while the servers answer: the copy is the one that was asked for.
        if (NewJob(Desired, Current, databases) is not { } job)
        {
            return;
        }

        var applied = afterApply ? Status : null;
        if (await AnalyseCopyAsync(job, applied) is { } agreed)
        {
            await RunCopyAsync(job, agreed, applied);
        }
    }

    // Returns the analysis when the copy can go on without another question; otherwise the status already says what happened.
    private async Task<CopyDatabaseReportDto?> AnalyseCopyAsync(CopyJob job, string? applied)
    {
        // The analysis asks both servers about every table: it says where it is, can be stopped and never runs forever.
        IsBusy = true;
        using var run = Operation.Begin(Strings.CompareCopyAnalysing);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(run.Token);
        cancellation.CancelAfter(AnalysisLimit);
        var bar = run.Progress(Describe(Strings.CompareCopyAnalysing));
        var lead = LeadOf(applied);
        ShowStatus(Strings.CompareCopyAnalysing, error: false);
        // A report queued before the answer may only arrive after it: it must not write over the result.
        var finished = false;
        var progress = new Progress<OperationProgress>(p =>
        {
            if (!finished)
            {
                ShowAnalysis(p);
                bar.Report(p);
            }
        });
        try
        {
            var analysis = await ReadAsync(
                () =>
                {
                    var request = job.Request(null);
                    return useCases.RunAsync<ICopyDatabaseUseCase, Result<CopyDatabaseReportDto>>(uc => uc.ExecuteAsync(request, progress, cancellation.Token));
                },
                job.Sides,
                cancellation.Token);
            finished = true;
            if (analysis.IsCancelled)
            {
                ShowStatus(
                    lead + (run.Token.IsCancellationRequested ? Strings.CompareCopyAnalysisStopped : Strings.Format(Strings.CompareCopyAnalysisTimeout, (int)AnalysisLimit.TotalMinutes)),
                    error: true);
                return null;
            }

            if (analysis.IsFailure)
            {
                ShowStatus(lead + Strings.Format(Strings.CompareCopyNotDone, Messages.Translate(analysis.Error!.Message)), error: true);
                return null;
            }

            var report = analysis.Value;
            ShowSummary(report, CopyStage.Planned, job.Replace);
            if (report.Confirmation is null)
            {
                ShowStatus(lead + Strings.CompareCopyAllHaveRows, error: true);
                return null;
            }

            var deletes = Emptied(report).Count > 0;
            if (report.SourceRows == 0 && !deletes)
            {
                ShowSuccess(lead + Strings.CompareCopyNoRows, applied);
                return null;
            }

            if (applied is not null && !deletes && SameDatabases(job))
            {
                // The user already agreed to bring the rows when the synchronization was confirmed.
                return report;
            }

            // Nothing is deleted before the user has seen which rows go away.
            AskCopy(job, report);
            ShowStatus(lead + Strings.CompareCopyAsk, error: false);
            return null;
        }
        finally
        {
            finished = true;
            IsBusy = false;
        }
    }

    private static Func<OperationProgress, (string Stage, string? Detail)> Describe(string stage) =>
        p => (stage, p.Total is > 0 ? $"{p.Completed} / {p.Total}" : null);

    // The databases the copy that waits for an answer was analysed on.
    private string _pendingCopyDatabases = string.Empty;

    private void AskCopy(CopyJob job, CopyDatabaseReportDto report)
    {
        _pendingCopyDatabases = DatabasesOf(job.Source, job.Target);
        PendingCopy = report;
    }

    // A connection may be edited while its session is closed: what was confirmed is only good for the same databases.
    private static string DatabasesOf(CompareSource source, CompareSource target) => source.Database + "\n" + target.Database;

    private static bool SameDatabases(CopyJob job) => DatabasesOf(job.Source, job.Target) == job.Databases;

    private static string LeadOf(string? applied) => applied is null ? string.Empty : applied + " ";

    private void ShowAnalysis(OperationProgress p)
    {
        if (p.Message is not null && p.Total > 0)
        {
            ShowStatus(Strings.Format(Strings.CompareCopyAnalysingTable, p.Stage, p.Completed ?? 0, p.Total ?? 0), error: false);
        }
    }

    // After a synchronization its own handler announces the whole result, once.
    private void ShowSuccess(string message, string? applied)
    {
        ShowStatus(message, error: false);
        if (applied is null)
        {
            UserNotices.Post(false, message);
        }
    }

    private bool CanAnswerCopy() => !IsBusy && PendingCopy is not null;

    /// <summary>Drops the copy; no row is written.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswerCopy))]
    private void CancelCopy()
    {
        if (PendingCopy is { } pending)
        {
            ShowSummary(pending, CopyStage.NotCopied, ReplaceTarget);
        }

        PendingCopy = null;
        ShowStatus(Strings.CompareCopyCancelled, error: false);
    }

    /// <summary>Copies the rows the user confirmed.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswerCopy))]
    private Task ConfirmCopyAsync() =>
        PendingCopy is { } pending && NewJob(Desired, Current, _pendingCopyDatabases) is { } job
            ? RunCopyAsync(job, pending, null)
            : Task.CompletedTask;

    // Copies what was analysed; after a synchronization, "applied" is its result, kept in front of the one of the copy.
    private async Task RunCopyAsync(CopyJob job, CopyDatabaseReportDto analysis, string? applied)
    {
        var lead = LeadOf(applied);
        PendingCopy = null;
        IsBusy = true;
        using var run = Operation.Begin(Strings.CompareCopying);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(run.Token);
        var bar = run.Progress(Describe(Strings.CompareCopying));
        ShowStatus(Strings.CompareCopying, error: false);
        var finished = false;
        var progress = new Progress<OperationProgress>(p =>
        {
            if (finished)
            {
                return;
            }

            // The tables are counted again before anything is written, which takes as long as the analysis did.
            ShowAnalysis(p);
            bar.Report(p);
            if (p.Message is null && p.Total is { } total && p.Stage != "transfer")
            {
                ShowStatus(Strings.Format(Strings.CompareCopyProgress, p.Stage, p.Completed ?? 0, total), error: false);
            }
        });

        Task<Result<CopyDatabaseReportDto>> CallAsync(string? token)
        {
            var request = job.Request(token);
            return useCases.RunAsync<ICopyDatabaseUseCase, Result<CopyDatabaseReportDto>>(uc => uc.ExecuteAsync(request, progress, cancellation.Token));
        }

        try
        {
            var reopen = !AllOpen(job.Sides);
            var result = reopen ? Result<CopyDatabaseReportDto>.Cancelled() : await CallAsync(analysis.Confirmation?.Token);
            if (reopen || (!cancellation.IsCancellationRequested && SessionWasClosed(result, job.Sides)))
            {
                // The copy that lost its session was undone (a doubtful commit is a report, not a failure). The confirmation died
                // with the session: the tables are analysed again, and only the same rows in the same databases go on unasked.
                var again = await OpenSidesAsync(job.Sides, renew: AllOpen(job.Sides)) is { } error ? error : await CallAsync(null);
                if (again.IsSuccess && (!SameDatabases(job) || !again.Value.Details.SequenceEqual(analysis.Details)))
                {
                    finished = true;
                    ShowSummary(again.Value, CopyStage.Planned, job.Replace);
                    if (again.Value.Confirmation is null)
                    {
                        ShowStatus(lead + Strings.CompareCopyAllHaveRows, error: true);
                        return;
                    }

                    AskCopy(job, again.Value);
                    ShowStatus(lead + Strings.CompareReopenAsk, error: true);
                    return;
                }

                result = again.IsSuccess ? await CallAsync(again.Value.Confirmation?.Token) : again;
            }

            finished = true;
            if (result.IsFailure)
            {
                ShowSummary(analysis, CopyStage.NotCopied, job.Replace);
                ShowStatus(
                    lead + (result.IsCancelled ? Strings.CompareCopyCancelled : Strings.Format(Strings.CompareCopyNotDone, Messages.Translate(result.Error!.Message))),
                    error: true);
                return;
            }

            var report = result.Value;
            var unknown = report.ErrorCode == "copy.commit_unknown";
            ShowSummary(
                report.Details.Count > 0 ? report : analysis,
                report.Applied ? CopyStage.Copied : unknown ? CopyStage.Unknown : CopyStage.NotCopied, job.Replace, report.FailedTable);
            if (report.Applied)
            {
                ShowSuccess(
                    lead + Strings.Format(Strings.CompareCopyDone, report.RowsCopied, report.Tables)
                    + (report.ZeroDates > 0 ? " " + Strings.Format(Strings.CompareCopyZeroDates, report.ZeroDates) : string.Empty)
                    + (report.SkippedTables.Count > 0 ? " " + Strings.Format(Strings.CompareCopySkipped, string.Join(", ", report.SkippedTables)) : string.Empty),
                    applied);
            }
            else if (unknown)
            {
                ShowStatus(lead + Strings.CompareCopyUnknown, error: true);
            }
            else if (report.Confirmation is not null)
            {
                ShowStatus(lead + Strings.CompareCopyChanged, error: true);
            }
            else
            {
                var reason = Messages.Translate(report.Message) ?? report.ErrorCode ?? string.Empty;
                ShowStatus(
                    lead + (report.FailedTable is { } failed
                        ? Strings.Format(Strings.CompareCopyFailed, failed, reason)
                        : Strings.Format(Strings.CompareCopyNotDone, reason)),
                    error: true);
            }
        }
        finally
        {
            finished = true;
            IsBusy = false;
        }
    }
}
