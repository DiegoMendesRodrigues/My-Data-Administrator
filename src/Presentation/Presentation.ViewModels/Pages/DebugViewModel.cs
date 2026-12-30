using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>A line of the routine being debugged.</summary>
public sealed partial class DebugLineViewModel(int number, string text, bool canBreak) : ObservableObject
{
    /// <summary>Line number, one based.</summary>
    public int Number { get; } = number;

    /// <summary>The source.</summary>
    public string Text { get; } = text;

    /// <summary>Whether a breakpoint can be put here.</summary>
    public bool CanBreak { get; } = canBreak;

    /// <summary>Name of the toggle for screen readers.</summary>
    public string BreakpointName => Strings.Format(Strings.DebugBreakpointAt, Number);

    /// <summary>Whether to stop here.</summary>
    [ObservableProperty]
    private bool _isBreakpoint;

    /// <summary>Whether the routine is stopped here.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Marker))]
    private bool _isCurrent;

    /// <summary>The arrow of the current line.</summary>
    public string Marker => IsCurrent ? "➜" : string.Empty;
}

/// <summary>The value being given to a parameter.</summary>
public sealed partial class DebugArgumentViewModel(DebugParameter parameter, int position) : ObservableObject
{
    /// <summary>Name and type.</summary>
    public string Label { get; } = $"{(parameter.Name.Length > 0 ? parameter.Name : "$" + position)} ({parameter.Type})";

    /// <summary>Whether it may be left out.</summary>
    public bool HasDefault { get; } = parameter.HasDefault;

    /// <summary>Text of the value.</summary>
    [ObservableProperty]
    private string _value = string.Empty;

    /// <summary>Send SQL NULL.</summary>
    [ObservableProperty]
    private bool _isNull;

    /// <summary>Leave the parameter out.</summary>
    [ObservableProperty]
    private bool _useDefault = parameter.HasDefault;

    internal DebugArgument ToArgument() => new(UseDefault, IsNull ? null : Value);
}

/// <summary>A variable at the current stop.</summary>
/// <param name="Name">Name.</param>
/// <param name="Value">Value as text.</param>
public sealed record DebugVariableRow(string Name, string Value);

/// <summary>
/// The debugger of PL/pgSQL (ADR-MDA-091, RF-MDA-028). The routine runs in a transaction that is undone unless the user keeps
/// it after the end; the screen says so all the time.
/// </summary>
public sealed partial class DebugViewModel(IUseCaseRunner useCases) : PageViewModel
{
    private SessionWorkspaceViewModel? _workspace;
    private string _objectId = string.Empty;
    private Guid? _debugId;
    private CancellationTokenSource? _running;
    private ConfirmationRequestDto? _confirmation;
    private bool _stopAtFirst;

    /// <inheritdoc />
    public override string Title => Strings.NavDebug;

    /// <summary>The lines of the routine.</summary>
    public ObservableCollection<DebugLineViewModel> Lines { get; } = [];

    /// <summary>The parameters to fill.</summary>
    public ObservableCollection<DebugArgumentViewModel> Arguments { get; } = [];

    /// <summary>The variables at the stop.</summary>
    public ObservableCollection<DebugVariableRow> Variables { get; } = [];

    /// <summary>What the call returned.</summary>
    public ObservableCollection<string> Output { get; } = [];

    /// <summary>The question before the routine runs or before its changes are kept.</summary>
    public ObservableCollection<string> ConfirmLines { get; } = [];

    /// <summary>Operation in course.</summary>
    public OperationViewModel Operation { get; } = new();

    /// <summary>Name of the routine.</summary>
    [ObservableProperty]
    private string _routineName = Strings.DebugNothing;

    /// <summary>Which way the routine is debugged.</summary>
    [ObservableProperty]
    private string? _modeText;

    /// <summary>What the user should know about this routine.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    private string? _note;

    /// <summary>The message of the last action.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether the last message is an error.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether a debugging is in progress.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(StartStepCommand), nameof(StartRunCommand), nameof(StepCommand), nameof(ContinueCommand), nameof(PauseCommand), nameof(StopCommand), nameof(KeepCommand))]
    private bool _isDebugging;

    /// <summary>Whether the routine is running between two stops.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StepCommand), nameof(ContinueCommand), nameof(PauseCommand), nameof(KeepCommand))]
    private bool _isRunning;

    /// <summary>Whether the routine ended and waits to be undone or kept.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StepCommand), nameof(ContinueCommand), nameof(PauseCommand), nameof(KeepCommand))]
    private bool _isFinished;

    /// <summary>Whether a question waits for the answer.</summary>
    [ObservableProperty]
    private bool _hasPendingConfirmation;

    /// <summary>Whether no debugging is in progress.</summary>
    public bool IsIdle => !IsDebugging;

    /// <summary>Whether there is a note.</summary>
    public bool HasNote => Note is not null;

    /// <summary>Page explanation.</summary>
    public string Intro => Strings.DebugIntro;

    /// <summary>Button that answers yes.</summary>
    public string ConfirmText => _confirmation is null ? Strings.DebugKeep : Strings.ConfirmRun;

    /// <summary>Button that answers no.</summary>
    public string DismissText => Strings.ConfirmCancel;

    /// <summary>Reads a routine and shows it. A debugging in progress is kept, and the user is told.</summary>
    public async Task ShowAsync(SessionWorkspaceViewModel workspace, string objectId)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        if (IsDebugging)
        {
            Say(Strings.DebugStillRunning, error: true);
            return;
        }

        _workspace = workspace;
        _objectId = objectId;
        Clear();
        Lines.Clear();
        Arguments.Clear();
        Note = null;
        ModeText = null;
        RoutineName = Strings.DebugNothing;
        using var operation = Operation.Begin(Strings.DebugReading, cancellable: false);
        var sessionId = workspace.Session.SessionId.Value;
        var read = await useCases.RunAsync<IRoutineDebugUseCases, Result<DebugRoutineDto>>(
            u => u.InspectAsync(sessionId, objectId, CancellationToken.None));
        if (read.IsFailure)
        {
            Fail(read.Error);
            return;
        }

        var routine = read.Value;
        RoutineName = routine.Name;
        ModeText = routine.Instrumented ? Strings.DebugModeInstrumented : Strings.DebugModeExtension;
        var breakable = routine.Lines.ToHashSet();
        var text = routine.Body.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < text.Length; i++)
        {
            var line = new DebugLineViewModel(i + 1, text[i], breakable.Contains(i + 1));
            line.PropertyChanged += OnLineChangedAsync;
            Lines.Add(line);
        }

        for (var index = 0; index < routine.Parameters.Count; index++)
        {
            Arguments.Add(new DebugArgumentViewModel(routine.Parameters[index], index + 1));
        }

        var notes = new List<string>();
        if (routine.ValuesHidden)
        {
            notes.Add(Strings.DebugValuesHidden);
        }

        if (routine.Warnings.Count > 0)
        {
            notes.Add(Strings.Format(Strings.DebugNotUndone, string.Join(", ", routine.Warnings)));
        }

        Note = notes.Count == 0 ? null : string.Join(' ', notes);
        StartStepCommand.NotifyCanExecuteChanged();
        StartRunCommand.NotifyCanExecuteChanged();
    }

    /// <inheritdoc />
    public override void OnWorkspaceClosed(SessionWorkspaceViewModel workspace)
    {
        base.OnWorkspaceClosed(workspace);
        if (ReferenceEquals(workspace, _workspace))
        {
            _ = StopAsync();
            _workspace = null;
            Lines.Clear();
            Arguments.Clear();
            Clear();
            Note = null;
            ModeText = null;
            RoutineName = Strings.DebugNothing;
        }
    }

    private bool CanStart() => !IsDebugging && Lines.Count > 0;

    private bool CanResume() => IsDebugging && !IsRunning && !IsFinished;

    private bool CanPause() => IsDebugging && IsRunning;

    private bool CanStop() => IsDebugging;

    private bool CanKeep() => IsDebugging && IsFinished && !IsRunning;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartStepAsync() => StartAsync(stopAtFirst: true, null);

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartRunAsync() => StartAsync(stopAtFirst: false, null);

    [RelayCommand(CanExecute = nameof(CanResume))]
    private Task StepAsync() => ResumeAsync(DebugCommand.Step);

    [RelayCommand(CanExecute = nameof(CanResume))]
    private Task ContinueAsync() => ResumeAsync(DebugCommand.Continue);

    [RelayCommand(CanExecute = nameof(CanPause))]
    private async Task PauseAsync()
    {
        if (_debugId is { } id)
        {
            await useCases.RunAsync<IRoutineDebugUseCases, bool>(u =>
            {
                u.Pause(id);
                return Task.FromResult(true);
            });
        }
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private async Task StopAsync()
    {
        DismissQuestion();
        if (_running is { } running)
        {
            // The resume in course ends the debugging and reports it.
            await running.CancelAsync();
            return;
        }

        await FinishAsync(commit: false);
    }

    [RelayCommand(CanExecute = nameof(CanKeep))]
    private void Keep()
    {
        _confirmation = null;
        Ask(Strings.Format(Strings.DebugKeepQuestion, RoutineName));
    }

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        var confirmation = _confirmation;
        DismissQuestion();
        if (confirmation is not null)
        {
            await StartAsync(_stopAtFirst, confirmation.Token);
        }
        else if (CanKeep())
        {
            await FinishAsync(commit: true);
        }
    }

    [RelayCommand]
    private void Dismiss() => DismissQuestion();

    private void Ask(string question)
    {
        ConfirmLines.Clear();
        ConfirmLines.Add(question);
        OnPropertyChanged(nameof(ConfirmText));
        HasPendingConfirmation = true;
    }

    private void DismissQuestion()
    {
        _confirmation = null;
        HasPendingConfirmation = false;
    }

    private async Task StartAsync(bool stopAtFirst, string? token)
    {
        if (_workspace is not { } workspace)
        {
            return;
        }

        DismissQuestion();
        Clear();
        _stopAtFirst = stopAtFirst;
        var request = new DebugStartRequest(workspace.Session.SessionId.Value, _objectId, [.. Arguments.Select(a => a.ToArgument())], token);
        IsDebugging = true;
        var started = await RunAsync(Strings.DebugPreparing, ct =>
            useCases.RunAsync<IRoutineDebugUseCases, Result<DebugStartDto>>(u => u.StartAsync(request, ct)));
        if (started.IsFailure)
        {
            IsDebugging = false;
            Fail(started.Error);
            return;
        }

        if (started.Value.Confirmation is { } confirmation)
        {
            IsDebugging = false;
            _confirmation = confirmation;
            Ask(new ConfirmationPromptViewModel(confirmation).Message);
            return;
        }

        _debugId = started.Value.DebugId;
        await ResumeAsync(stopAtFirst ? DebugCommand.Step : DebugCommand.Continue);
    }

    private async Task ResumeAsync(DebugCommand command)
    {
        if (_debugId is not { } id)
        {
            return;
        }

        Say(null, error: false);
        SetCurrent(0);
        IReadOnlyList<int> breakpoints = Breakpoints();
        var stop = await RunAsync(Strings.DebugRunning, ct =>
            useCases.RunAsync<IRoutineDebugUseCases, Result<DebugStop>>(u => u.ResumeAsync(id, command, breakpoints, ct)));
        if (stop.IsFailure)
        {
            // The use case has already undone everything and closed its sessions.
            _debugId = null;
            IsDebugging = false;
            Variables.Clear();
            if (stop.IsCancelled)
            {
                Say(Strings.DebugUndone, error: false);
            }
            else
            {
                Fail(stop.Error);
            }

            return;
        }

        Show(stop.Value);
    }

    private void Show(DebugStop stop)
    {
        Variables.Clear();
        if (stop.Finished)
        {
            IsFinished = true;
            foreach (var row in stop.Output)
            {
                Output.Add(row);
            }

            Say(Strings.DebugFinished, error: false);
            return;
        }

        SetCurrent(stop.Line);
        foreach (var row in Parse(stop.Variables))
        {
            Variables.Add(row);
        }

        Say(Strings.Format(Strings.DebugStoppedAt, stop.Line), error: false);
    }

    private async Task FinishAsync(bool commit)
    {
        if (_debugId is not { } id)
        {
            return;
        }

        _debugId = null;
        var ended = await useCases.RunAsync<IRoutineDebugUseCases, Result<Unit>>(u => u.FinishAsync(id, commit, CancellationToken.None));
        IsDebugging = false;
        IsFinished = false;
        SetCurrent(0);
        if (ended.IsFailure)
        {
            Fail(ended.Error);
        }
        else
        {
            Say(commit ? Strings.DebugKept : Strings.DebugUndone, error: false);
        }
    }

    private async Task<T> RunAsync<T>(string stage, Func<CancellationToken, Task<T>> action)
    {
        using var source = new CancellationTokenSource();
        using var operation = Operation.Begin(stage, cancellable: false);
        _running = source;
        IsRunning = true;
        try
        {
            return await action(source.Token);
        }
        finally
        {
            _running = null;
            IsRunning = false;
        }
    }

    private static IEnumerable<DebugVariableRow> Parse(string? json)
    {
        if (json is null)
        {
            return [];
        }

        using var document = JsonDocument.Parse(json);
        return [.. document.RootElement.EnumerateObject()
            .Select(p => new DebugVariableRow(p.Name, p.Value.ValueKind == JsonValueKind.Null ? "NULL" : p.Value.ToString()))];
    }

    private IReadOnlyList<int> Breakpoints() => [.. Lines.Where(l => l.IsBreakpoint).Select(l => l.Number)];

    private void SetCurrent(int number)
    {
        foreach (var line in Lines)
        {
            line.IsCurrent = line.Number == number;
        }
    }

    private async void OnLineChangedAsync(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DebugLineViewModel.IsBreakpoint) && _debugId is { } id)
        {
            IReadOnlyList<int> breakpoints = Breakpoints();
            await useCases.RunAsync<IRoutineDebugUseCases, bool>(u =>
            {
                u.SetBreakpoints(id, breakpoints);
                return Task.FromResult(true);
            });
        }
    }

    private void Clear()
    {
        Variables.Clear();
        Output.Clear();
        IsFinished = false;
        SetCurrent(0);
        DismissQuestion();
        Say(null, error: false);
    }

    private void Fail(Error error) => Say(ErrorTexts.Describe(error.Code, error.Message), error: true);

    private void Say(string? text, bool error)
    {
        StatusIsError = error;
        Status = text;
    }
}
