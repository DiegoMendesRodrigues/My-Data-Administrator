using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>The form of a sequence (ADR-MDA-093): only the fields the database accepts, and in an alteration only what changed.</summary>
public sealed partial class AdminActionViewModel
{
    private SequenceOptions _sequenceOptions;
    private SequenceSpec _current = new();

    /// <summary>Whether the form is of a sequence.</summary>
    public bool NeedsSequence => Kind is AdminActionKind.CreateSequence or AdminActionKind.AlterSequence;

    /// <summary>First value; only of a new sequence.</summary>
    [ObservableProperty]
    private string _sequenceStart = string.Empty;

    /// <summary>Increment.</summary>
    [ObservableProperty]
    private string _sequenceIncrement = string.Empty;

    /// <summary>Lowest value.</summary>
    [ObservableProperty]
    private string _sequenceMinimum = string.Empty;

    /// <summary>Highest value.</summary>
    [ObservableProperty]
    private string _sequenceMaximum = string.Empty;

    /// <summary>Values kept ready.</summary>
    [ObservableProperty]
    private string _sequenceCache = string.Empty;

    /// <summary>Next value to set.</summary>
    [ObservableProperty]
    private string _sequenceRestart = string.Empty;

    /// <summary>Whether it starts again after the last value.</summary>
    [ObservableProperty]
    private bool _sequenceCycle;

    /// <summary>Whether the first value can be set.</summary>
    public bool ShowStart => Kind == AdminActionKind.CreateSequence && _sequenceOptions.HasFlag(SequenceOptions.Start);

    /// <summary>Whether the increment can be set.</summary>
    public bool ShowIncrement => _sequenceOptions.HasFlag(SequenceOptions.Increment);

    /// <summary>Whether the lowest and highest values can be set.</summary>
    public bool ShowBounds => _sequenceOptions.HasFlag(SequenceOptions.Bounds);

    /// <summary>Whether the cycle can be set.</summary>
    public bool ShowCycle => _sequenceOptions.HasFlag(SequenceOptions.Cycle);

    /// <summary>Whether the cache can be set.</summary>
    public bool ShowCache => _sequenceOptions.HasFlag(SequenceOptions.Cache);

    /// <summary>Whether the next value can be set.</summary>
    public bool ShowRestart => Kind == AdminActionKind.AlterSequence && _sequenceOptions.HasFlag(SequenceOptions.Restart);

    /// <summary>Label.</summary>
    public string StartText => Strings.AdminSequenceStart;

    /// <summary>Label.</summary>
    public string IncrementText => Strings.AdminSequenceIncrement;

    /// <summary>Label.</summary>
    public string MinimumText => Strings.AdminSequenceMinimum;

    /// <summary>Label.</summary>
    public string MaximumText => Strings.AdminSequenceMaximum;

    /// <summary>Label.</summary>
    public string CacheText => Strings.AdminSequenceCache;

    /// <summary>Label.</summary>
    public string RestartText => Strings.AdminSequenceRestart;

    /// <summary>Label.</summary>
    public string CycleText => Strings.AdminSequenceCycle;

    private async Task LoadSequenceAsync()
    {
        IsBusy = true;
        try
        {
            var profile = _owner.Profile.ConnectorId;
            var connectors = await _owner.RunAsync<IListConnectorsUseCase, IReadOnlyList<ConnectorDto>>(u => Task.FromResult(u.Execute()));
            _sequenceOptions = connectors.FirstOrDefault(c => c.Id == profile)?.Sequences ?? SequenceOptions.None;
            foreach (var name in new[] { nameof(ShowStart), nameof(ShowIncrement), nameof(ShowBounds), nameof(ShowCycle), nameof(ShowCache), nameof(ShowRestart) })
            {
                OnPropertyChanged(name);
            }

            if (Kind != AdminActionKind.AlterSequence)
            {
                return;
            }

            var session = _owner.Session.SessionId.Value;
            var id = _node!.Object.Id;
            var read = await _owner.RunAsync<IReadSequenceUseCase, Result<SequenceSpec>>(u => u.ExecuteAsync(session, id, CancellationToken.None));
            if (read.IsFailure)
            {
                Fail(read.Error);
                return;
            }

            _current = read.Value;
            SequenceIncrement = Text(_current.Increment);
            SequenceMinimum = Text(_current.Minimum);
            SequenceMaximum = Text(_current.Maximum);
            SequenceCache = Text(_current.Cache);
            SequenceCycle = _current.Cycle == true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string Text(decimal? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static decimal? Number(string text) =>
        decimal.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;

    // A text that is not a whole number is refused before anything is built, instead of being left out without a word.
    private bool SequenceIsValid() =>
        new[] { SequenceStart, SequenceIncrement, SequenceMinimum, SequenceMaximum, SequenceCache, SequenceRestart }
            .All(t => string.IsNullOrWhiteSpace(t) || Number(t) is not null)
        && (Number(SequenceCache) is not { } cache || (cache >= 0 && cache <= long.MaxValue));

    private SequenceSpec SequenceOfForm()
    {
        var alter = Kind == AdminActionKind.AlterSequence;
        decimal? Changed(string text, decimal? current) => Number(text) is { } value && (!alter || value != current) ? value : null;
        return new SequenceSpec(
            ShowStart ? Number(SequenceStart) : null,
            ShowIncrement ? Changed(SequenceIncrement, _current.Increment) : null,
            ShowBounds ? Changed(SequenceMinimum, _current.Minimum) : null,
            ShowBounds ? Changed(SequenceMaximum, _current.Maximum) : null,
            ShowCycle && SequenceCycle != (alter && _current.Cycle == true) ? SequenceCycle : null,
            ShowCache ? (long?)Changed(SequenceCache, _current.Cache) : null,
            ShowRestart ? Number(SequenceRestart) : null);
    }

    // The script on screen is of the old values.
    private void SequenceChanged()
    {
        if (NeedsSequence && _preview is not null && !IsDone)
        {
            ResetPreview();
            Status = null;
        }
    }

    partial void OnSequenceStartChanged(string value) => SequenceChanged();

    partial void OnSequenceIncrementChanged(string value) => SequenceChanged();

    partial void OnSequenceMinimumChanged(string value) => SequenceChanged();

    partial void OnSequenceMaximumChanged(string value) => SequenceChanged();

    partial void OnSequenceCacheChanged(string value) => SequenceChanged();

    partial void OnSequenceRestartChanged(string value) => SequenceChanged();

    partial void OnSequenceCycleChanged(bool value) => SequenceChanged();
}
