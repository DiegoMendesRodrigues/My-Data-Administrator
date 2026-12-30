using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;

using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Assistant;

/// <summary>A suggested block with its risk; inserting it only writes text.</summary>
/// <param name="Sql">The text.</param>
/// <param name="Badge">Risk label; empty for reads.</param>
public sealed record AiBlockItem(string Sql, string Badge)
{
    /// <summary>Whether a label shows.</summary>
    public bool HasBadge => Badge.Length > 0;
}

/// <summary>The SQL assistant panel (RF-MDA-060/061, ADR-MDA-050): request, preview, approval, answer as text.</summary>
public sealed partial class AiAssistantViewModel(IUseCaseRunner useCases, IAiEditorContext editor) : ObservableObject
{
    private AiPreviewDto? _preview;

    /// <summary>Button and panel title.</summary>
#pragma warning disable CA1822 // Bound by the view.
    public string TitleText => Strings.AiAssistantTitle;
#pragma warning restore CA1822

    /// <summary>Configured providers.</summary>
    public ObservableCollection<AiProviderDto> Providers { get; } = [];

    /// <summary>What can be asked.</summary>
    public IReadOnlyList<ChoiceItem> Tasks { get; } =
    [
        new(AiTasks.Generate, Strings.AiTaskGenerate), new(AiTasks.Explain, Strings.AiTaskExplain),
        new(AiTasks.Fix, Strings.AiTaskFix), new(AiTasks.Format, Strings.AiTaskFormat),
        new(AiTasks.Advise, Strings.AiTaskAdvise), new(AiTasks.ReviewSchema, Strings.AiTaskSchema), new(AiTasks.Diagnose, Strings.AiTaskDiagnose),
        new(AiTasks.Document, Strings.AiTaskDocument), new(AiTasks.Convert, Strings.AiTaskConvert),
    ];

    /// <summary>How much context goes.</summary>
    public IReadOnlyList<ChoiceItem> Levels { get; } =
    [
        new(nameof(AiContextLevel.None), Strings.AiLevelNone), new(nameof(AiContextLevel.Structure), Strings.AiLevelStructure),
        new(nameof(AiContextLevel.StructureAndQuery), Strings.AiLevelQuery), new(nameof(AiContextLevel.StructureAndPlan), Strings.AiLevelPlan),
    ];

    /// <summary>Dialects a statement can be converted to.</summary>
    public ObservableCollection<ChoiceItem> Targets { get; } = [];

    /// <summary>Chosen target dialect.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedTarget;

    /// <summary>Whether the target dialect is asked.</summary>
    public bool IsConversion => SelectedTask?.Value == AiTasks.Convert;

    /// <summary>SQL blocks of the answer.</summary>
    public ObservableCollection<AiBlockItem> Blocks { get; } = [];

    /// <summary>Whether the panel shows.</summary>
    [ObservableProperty]
    private bool _isOpen;

    /// <summary>Chosen provider.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrepareCommand))]
    private AiProviderDto? _selectedProvider;

    /// <summary>Chosen task.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConversion))]
    private ChoiceItem? _selectedTask;

    /// <summary>Chosen context level.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedLevel;

    /// <summary>What the user asks.</summary>
    [ObservableProperty]
    private string _instruction = string.Empty;

    /// <summary>Tables to describe, separated by commas.</summary>
    [ObservableProperty]
    private string _tables = string.Empty;

    /// <summary>The exact text that would be sent.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreview))]
    private string? _previewText;

    /// <summary>Destination, size and warnings.</summary>
    [ObservableProperty]
    private string? _previewInfo;

    /// <summary>Whether the provider still needs authorization.</summary>
    [ObservableProperty]
    private bool _needsConsent;

    /// <summary>The answer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnswer))]
    private string? _answer;

    /// <summary>Message about the last action.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether there is a preview waiting.</summary>
    public bool HasPreview => PreviewText is not null;

    /// <summary>Whether there is an answer.</summary>
    public bool HasAnswer => Answer is not null;

    [RelayCommand]
    private async Task ToggleAsync()
    {
        IsOpen = !IsOpen;
        if (IsOpen)
        {
            await LoadAsync();
        }
    }

    /// <summary>Loads the providers; says so when AI is off.</summary>
    public async Task LoadAsync()
    {
        SelectedTask ??= Tasks[1];
        SelectedLevel ??= Levels[2];
        var settings = await useCases.RunAsync<IAiProviderUseCases, Result<AiSettingsDto>>(u => u.GetSettingsAsync(CancellationToken.None));
        var listed = await useCases.RunAsync<IAiProviderUseCases, Result<IReadOnlyList<AiProviderDto>>>(u => u.ListAsync(CancellationToken.None));
        var chosen = SelectedProvider?.Id;
        Providers.Clear();
        foreach (var provider in listed.IsSuccess ? listed.Value : [])
        {
            Providers.Add(provider);
        }

        SelectedProvider = Providers.FirstOrDefault(p => p.Id == chosen) ?? (Providers.Count > 0 ? Providers[0] : null);
        if (Targets.Count == 0)
        {
            var connectors = await useCases.RunAsync<IListConnectorsUseCase, IReadOnlyList<ConnectorDto>>(u => Task.FromResult(u.Execute()));
            foreach (var connector in connectors.Where(c => c.Family == "Relational" && c.Id != editor.ConnectorId))
            {
                Targets.Add(new ChoiceItem(connector.Id, connector.DisplayName));
            }
        }

        if (Tables.Length == 0 && editor.SelectedObjectName() is { } name)
        {
            Tables = name;
        }

        Status = settings.IsSuccess && !settings.Value.Enabled ? Strings.AiOff
            : Providers.Count == 0 ? Strings.AiNoProvider : null;
    }

    private bool CanPrepare => SelectedProvider is not null;

    [RelayCommand(CanExecute = nameof(CanPrepare), AllowConcurrentExecutions = false)]
    private async Task PrepareAsync(CancellationToken cancellationToken)
    {
        DiscardPreview();
        var level = Enum.Parse<AiContextLevel>(SelectedLevel?.Value ?? nameof(AiContextLevel.StructureAndQuery));
        var request = new AiContextRequest(
            SelectedProvider!.Id, SelectedTask?.Value ?? AiTasks.Explain, Instruction, editor.ConnectorId, level, editor.SessionId,
            Tables.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), editor.CurrentSql(), SelectedTarget?.Value);
        Status = Strings.AiPreparing;
        var prepared = await useCases.RunAsync<IAiAssistantUseCases, Result<AiPreviewDto>>(u => u.PrepareAsync(request, cancellationToken));
        if (prepared.IsFailure)
        {
            Status = prepared.IsCancelled ? Strings.AiCancelled : Messages.Translate(prepared.Error!.Message);
            UserNotices.Remember(true, Status);
            return;
        }

        _preview = prepared.Value;
        PreviewText = string.Join("\n\n", _preview.Messages.Select(m => $"[{m.Role}]\n{m.Text}"));
        var info = string.Format(
            CultureInfo.CurrentCulture, Strings.AiPreviewInfo, _preview.Host, _preview.Model, _preview.Characters, _preview.EstimatedTokens, _preview.MaskedValues);
        if (_preview.Cost is { } cost)
        {
            info += " " + string.Format(CultureInfo.CurrentCulture, Strings.AiCost, cost.InputUsd, cost.OutputUsdPerMillion, cost.CatalogDate);
        }

        PreviewInfo = _preview.Truncated ? $"{info} {Strings.AiTruncated}" : info;
        NeedsConsent = _preview.NeedsConsent;
        SendCommand.NotifyCanExecuteChanged();
        Status = NeedsConsent ? string.Format(CultureInfo.CurrentCulture, Strings.AiConsentNeeded, _preview.Host) : null;
    }

    [RelayCommand]
    private async Task AuthorizeAsync()
    {
        if (_preview is null)
        {
            return;
        }

        var id = _preview.ProviderId;
        var granted = await useCases.RunAsync<IAiAssistantUseCases, Result<Unit>>(u => u.GrantConsentAsync(id, CancellationToken.None));
        if (granted.IsFailure)
        {
            Status = Messages.Translate(granted.Error!.Message);
            UserNotices.Remember(true, Status);
            return;
        }

        NeedsConsent = false;
        Status = null;
        SendCommand.NotifyCanExecuteChanged();
    }

    private bool CanSend => _preview is not null && !NeedsConsent;

    [RelayCommand(CanExecute = nameof(CanSend), IncludeCancelCommand = true, AllowConcurrentExecutions = false)]
    private async Task SendAsync(CancellationToken cancellationToken)
    {
        var preview = _preview!;
        DiscardPreview();
        Answer = null;
        Blocks.Clear();
        Status = Strings.AiWaiting;
        var request = new AiSendRequest(preview.ProviderId, preview.Messages, preview.Token);
        var sent = await useCases.RunAsync<IAiAssistantUseCases, Result<AiAnswerDto>>(u => u.SendAsync(request, null, cancellationToken));
        if (sent.IsFailure)
        {
            Status = sent.IsCancelled ? Strings.AiCancelled : Messages.Translate(sent.Error!.Message);
            UserNotices.Remember(true, Status);
            return;
        }

        Answer = sent.Value.Text;
        foreach (var block in sent.Value.Blocks)
        {
            Blocks.Add(new AiBlockItem(block.Sql, block.Risk switch
            {
                AiRisks.Destructive => Strings.AiRiskDestructive,
                AiRisks.Changes => Strings.AiRiskChanges,
                AiRisks.Unknown => Strings.AiRiskUnknown,
                _ => string.Empty,
            }));
        }

        Status = string.Format(CultureInfo.CurrentCulture, Strings.AiAnsweredBy, sent.Value.Model);
    }

    [RelayCommand]
    private void Discard() => DiscardPreview();

    [RelayCommand]
    private void Insert(AiBlockItem block) => Status = editor.Insert(block.Sql) ? Strings.AiInserted : Strings.AiEditorBusy;

    private void DiscardPreview()
    {
        _preview = null;
        PreviewText = null;
        PreviewInfo = null;
        NeedsConsent = false;
        SendCommand.NotifyCanExecuteChanged();
    }

    // What is shown must be what goes: any change of the inputs drops the preview.
    partial void OnSelectedProviderChanged(AiProviderDto? value) => DiscardPreview();

    partial void OnSelectedTaskChanged(ChoiceItem? value) => DiscardPreview();

    partial void OnSelectedTargetChanged(ChoiceItem? value) => DiscardPreview();

    partial void OnSelectedLevelChanged(ChoiceItem? value) => DiscardPreview();

    partial void OnInstructionChanged(string value) => DiscardPreview();

    partial void OnTablesChanged(string value) => DiscardPreview();
}
