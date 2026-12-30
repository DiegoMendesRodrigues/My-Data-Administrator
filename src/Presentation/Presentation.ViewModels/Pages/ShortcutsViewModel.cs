using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>Ajuda, Teclas de atalho: every function and its keys, which the user can change.</summary>
public sealed partial class ShortcutsViewModel : ViewModelBase
{
    private readonly ShortcutMap _map;

    /// <summary>The key press waiting for a confirmation: its keys belong to another function.</summary>
    private (ShortcutRowViewModel Row, string Gesture)? _pending;

    /// <summary>Creates the window content.</summary>
    public ShortcutsViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _map = shell.Shortcuts;
        Groups = [.. ShortcutRegistry.All
            .GroupBy(c => c.Area)
            .Select(g => new ShortcutGroupViewModel(Title(g.Key), [.. g.Select(c => new ShortcutRowViewModel(this, c, c.Name(shell)))]))];
        Refresh();
    }

    /// <summary>The functions by menu.</summary>
    public IReadOnlyList<ShortcutGroupViewModel> Groups { get; }

    /// <summary>The function waiting for a key press.</summary>
    [ObservableProperty]
    private ShortcutRowViewModel? _capturing;

    /// <summary>What to do, or why the keys were refused.</summary>
    [ObservableProperty]
    private string? _message;

    /// <summary>Whether a replacement waits for the user's answer.</summary>
    [ObservableProperty]
    private bool _isConfirming;

    /// <summary>Starts waiting for the keys of a function.</summary>
    public void Capture(ShortcutRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        Clear();
        Capturing = row;
        Message = Strings.Format(Strings.ShortcutsPress, row.Name);
    }

    /// <summary>Receives the keys pressed while capturing.</summary>
    public async Task AssignAsync(string gesture)
    {
        if (Capturing is not { } row)
        {
            return;
        }

        if (!ShortcutRegistry.IsAllowed(gesture))
        {
            Message = Strings.Format(Strings.ShortcutsNotAllowed, gesture);
            return;
        }

        Capturing = null;
        var owner = Groups.SelectMany(g => g.Items).FirstOrDefault(r => r != row && !r.IsFixed && r.Keys == gesture);
        if (owner is not null)
        {
            _pending = (row, gesture);
            IsConfirming = true;
            Message = Strings.Format(Strings.ShortcutsConflict, gesture, owner.Name);
            return;
        }

        await SetAsync(row, gesture);
    }

    /// <summary>Takes the keys of a function away.</summary>
    public Task RemoveAsync(ShortcutRowViewModel row) => SetAsync(row, null);

    /// <summary>Stops capturing or gives up a replacement.</summary>
    [RelayCommand]
    public void Clear()
    {
        _pending = null;
        Capturing = null;
        IsConfirming = false;
        Message = null;
    }

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (_pending is { } pending)
        {
            await SetAsync(pending.Row, pending.Gesture);
        }
    }

    [RelayCommand]
    private async Task RestoreDefaultsAsync()
    {
        Clear();
        var saved = await _map.RestoreDefaultsAsync();
        Refresh();
        Message = saved.IsFailure ? Messages.Translate(saved.Error.Message) : null;
    }

    private async Task SetAsync(ShortcutRowViewModel row, string? gesture)
    {
        Clear();
        var saved = await _map.SetAsync(row.Id, gesture);
        Refresh();
        Message = saved.IsFailure ? Messages.Translate(saved.Error.Message) : null;
    }

    private void Refresh()
    {
        foreach (var row in Groups.SelectMany(g => g.Items))
        {
            row.Keys = row.IsFixed ? row.Default : _map[row.Id];
        }
    }

    private static string Title(ShortcutArea area) => area switch
    {
        ShortcutArea.File => Strings.MenuFile,
        ShortcutArea.Project => Strings.MenuProject,
        ShortcutArea.Database => Strings.MenuDatabase,
        ShortcutArea.Sql => Strings.MenuSql,
        ShortcutArea.Tools => Strings.MenuTools,
        ShortcutArea.Edit => Strings.MenuEdit,
        ShortcutArea.View => Strings.ShortcutsGroupView,
        _ => Strings.ShortcutsGroupDiagram,
    };
}

/// <summary>Functions of one menu.</summary>
/// <param name="Title">Name of the menu.</param>
/// <param name="Items">Its functions.</param>
public sealed record ShortcutGroupViewModel(string Title, IReadOnlyList<ShortcutRowViewModel> Items);

/// <summary>One function in the shortcuts window.</summary>
public sealed partial class ShortcutRowViewModel : ViewModelBase
{
    private readonly ShortcutsViewModel _owner;
    private readonly ShortcutCommand _command;

    internal ShortcutRowViewModel(ShortcutsViewModel owner, ShortcutCommand command, string name)
    {
        _owner = owner;
        _command = command;
        Name = name;
    }

    /// <summary>Function identifier.</summary>
    public string Id => _command.Id;

    /// <summary>Function name.</summary>
    public string Name { get; }

    /// <summary>Keys out of the box.</summary>
    public string? Default => _command.Default;

    /// <summary>Whether the keys cannot be changed.</summary>
    public bool IsFixed => _command.Fixed;

    /// <summary>Whether the keys can be changed.</summary>
    public bool CanChange => !_command.Fixed;

    /// <summary>Keys in force.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasKeys))]
    private string? _keys;

    /// <summary>Whether there are keys to remove.</summary>
    public bool HasKeys => CanChange && Keys is not null;

    /// <summary>Accessible name of the change button.</summary>
    public string ChangeName => Strings.Format(Strings.ShortcutsChangeName, Name);

    /// <summary>Accessible name of the remove button.</summary>
    public string RemoveName => Strings.Format(Strings.ShortcutsRemoveName, Name);

    [RelayCommand]
    private void Change() => _owner.Capture(this);

    [RelayCommand]
    private Task RemoveAsync() => _owner.RemoveAsync(this);
}
