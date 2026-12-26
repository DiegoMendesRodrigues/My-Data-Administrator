using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.ItemEditing;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Items;

/// <summary>What the user asked to do with a key.</summary>
public enum KeyEditMode
{
    /// <summary>Change its content.</summary>
    Edit,

    /// <summary>Set or remove its expiry.</summary>
    Expiry,

    /// <summary>Remove the key.</summary>
    Delete,

    /// <summary>Create a key.</summary>
    New,
}

/// <summary>A field, item or member shown in the list of a key.</summary>
/// <param name="Item">The item as read.</param>
/// <param name="Position">Position, name or number shown first.</param>
/// <param name="Value">Value shown.</param>
public sealed record KeyItemViewModel(KeyItem Item, string Position, string Value);

/// <summary>Editing of one key, one operation at a time (ADR-MDA-081).</summary>
public sealed partial class KeyEditViewModel : ItemEditViewModel
{
    private const int ShownLength = 200;
    private const long LongList = 100_000;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private readonly int _database;
    private readonly byte[] _key;
    private KeySnapshot? _snapshot;

    internal KeyEditViewModel(
        SessionWorkspaceViewModel workspace, int database, byte[] key, string keyName, KeyEditMode mode, Func<Task> saved)
        : base(
            workspace,
            mode == KeyEditMode.New
                ? Strings.Format(Strings.ItemTitleNewKey, database)
                : Strings.Format(Strings.ItemTitleKey, keyName, database),
            saved)
    {
        _database = database;
        _key = key;
        KeyName = keyName;
        Mode = mode;
        TypeChoices =
        [
            new(nameof(KeyKind.String), Strings.ItemTypeString),
            new(nameof(KeyKind.Hash), Strings.ItemTypeHash),
            new(nameof(KeyKind.List), Strings.ItemTypeList),
            new(nameof(KeyKind.Set), Strings.ItemTypeSet),
            new(nameof(KeyKind.SortedSet), Strings.ItemTypeSortedSet),
        ];
        _selectedType = TypeChoices[0];
    }

    /// <summary>What the window does.</summary>
    public KeyEditMode Mode { get; }

    /// <summary>Key name shown; typed for a new key.</summary>
    [ObservableProperty]
    private string _keyName;

    /// <summary>Type and length of the key.</summary>
    [ObservableProperty]
    private string _typeText = string.Empty;

    /// <summary>Time left to live.</summary>
    [ObservableProperty]
    private string _ttlText = string.Empty;

    /// <summary>Items read of a list, set, hash or sorted set.</summary>
    public ObservableCollection<KeyItemViewModel> Items { get; } = [];

    /// <summary>The chosen item.</summary>
    [ObservableProperty]
    private KeyItemViewModel? _selectedItem;

    /// <summary>Value of a text key.</summary>
    [ObservableProperty]
    private string _textValue = string.Empty;

    /// <summary>Field of a hash.</summary>
    [ObservableProperty]
    private string _fieldText = string.Empty;

    /// <summary>Value of an item, or member of a set.</summary>
    [ObservableProperty]
    private string _itemText = string.Empty;

    /// <summary>Score of a sorted set member.</summary>
    [ObservableProperty]
    private string _scoreText = string.Empty;

    /// <summary>Seconds to live.</summary>
    [ObservableProperty]
    private string _ttlSecondsText = string.Empty;

    /// <summary>Types a new key can have.</summary>
    public IReadOnlyList<ChoiceItem> TypeChoices { get; }

    /// <summary>Type of a new key.</summary>
    [ObservableProperty]
    private ChoiceItem _selectedType;

    /// <summary>Whether the content of a key shows.</summary>
    public bool IsEditMode => Mode == KeyEditMode.Edit;

    /// <summary>Whether the expiry shows.</summary>
    public bool IsExpiryMode => Mode == KeyEditMode.Expiry;

    /// <summary>Whether a new key is being written.</summary>
    public bool IsNewMode => Mode == KeyEditMode.New;

    /// <summary>Whether the text editor shows.</summary>
    public bool ShowsText => IsEditMode && Type == KeyKind.String && _snapshot?.Text is { } text && Editable(text);

    /// <summary>Whether the list of items shows.</summary>
    public bool ShowsItems => IsEditMode && Type is KeyKind.Hash or KeyKind.List or KeyKind.Set or KeyKind.SortedSet;

    /// <summary>Whether the field box shows.</summary>
    public bool ShowsField => (ShowsItems && Type == KeyKind.Hash) || (IsNewMode && NewType == KeyKind.Hash);

    /// <summary>Whether the score box shows.</summary>
    public bool ShowsScore => (ShowsItems && Type == KeyKind.SortedSet) || (IsNewMode && NewType == KeyKind.SortedSet);

    /// <summary>Whether the value box of items shows.</summary>
    public bool ShowsItemBox => ShowsItems || IsNewMode;

    /// <summary>Whether the list buttons show.</summary>
    public bool ShowsListButtons => ShowsItems && Type == KeyKind.List;

    /// <summary>Whether items can be added.</summary>
    public bool ShowsAddButton => ShowsItems && Type != KeyKind.List;

    /// <summary>Label of the value box.</summary>
    public string ItemLabel => (IsNewMode ? NewType : Type) is KeyKind.Set or KeyKind.SortedSet ? Strings.ItemMember : Strings.ItemValue;

    /// <summary>Label.</summary>
    public string FieldLabel => Strings.ItemField;

    /// <summary>Label.</summary>
    public string ScoreLabel => Strings.ItemScore;

    /// <summary>Label.</summary>
    public string SecondsLabel => Strings.ItemSeconds;

    /// <summary>Label.</summary>
    public string KeyNameLabel => Strings.ItemKeyName;

    /// <summary>Label.</summary>
    public string TypeLabel => Strings.ItemTypeLabel;

    /// <summary>Label.</summary>
    public string SaveText => Strings.ItemReview;

    /// <summary>Label.</summary>
    public string AddText => Strings.ItemAdd;

    /// <summary>Label.</summary>
    public string ChangeText => Strings.ItemChange;

    /// <summary>Label.</summary>
    public string RemoveText => Strings.ItemRemove;

    /// <summary>Label.</summary>
    public string PushHeadText => Strings.ItemPushHead;

    /// <summary>Label.</summary>
    public string PushTailText => Strings.ItemPushTail;

    /// <summary>Label.</summary>
    public string SetExpiryText => Strings.ItemSetExpiry;

    /// <summary>Label.</summary>
    public string RemoveExpiryText => Strings.ItemRemoveExpiry;

    /// <summary>Label.</summary>
    public string DeleteKeyText => Strings.ItemDeleteKey;

    /// <summary>Label.</summary>
    public string CreateText => Strings.ItemCreate;

    /// <summary>Whether the delete button shows.</summary>
    public bool ShowsDelete => !IsNewMode && _snapshot is not null;

    private KeyKind Type => _snapshot?.Type ?? KeyKind.Other;

    private KeyKind NewType => Enum.Parse<KeyKind>(SelectedType.Value);

    partial void OnSelectedTypeChanged(ChoiceItem value)
    {
        DropConfirmation();
        Raise();
    }

    partial void OnSelectedItemChanged(KeyItemViewModel? value)
    {
        DropConfirmation();
        if (value is null)
        {
            return;
        }

        FieldText = value.Item.Name is { } name ? Show(name) : string.Empty;
        ItemText = value.Item.Value is { } item ? Show(item) : string.Empty;
        ScoreText = value.Item.Score?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty;
    }

    partial void OnTextValueChanged(string value) => DropConfirmation();

    partial void OnItemTextChanged(string value) => DropConfirmation();

    partial void OnFieldTextChanged(string value) => DropConfirmation();

    partial void OnScoreTextChanged(string value) => DropConfirmation();

    partial void OnTtlSecondsTextChanged(string value) => DropConfirmation();

    partial void OnKeyNameChanged(string value) => DropConfirmation();

    /// <inheritdoc />
    public override async Task LoadAsync()
    {
        DropConfirmation();
        if (IsNewMode)
        {
            Raise();
            return;
        }

        Result<KeySnapshot> read;
        using (var run = Operation.Begin(Strings.ItemReading))
        {
            var progress = run.Progress(report =>
                (Strings.ItemReading, Strings.Format(Strings.ItemReadCount, report.Completed, report.Total)));
            read = await Workspace.RunAsync<IOpenKeyUseCase, Result<KeySnapshot>>(
                uc => uc.ExecuteAsync(SessionId, _database, _key, progress, run.Token));
        }

        if (read.IsFailure)
        {
            if (read.IsCancelled)
            {
                Status = Strings.ItemCancelled;
            }
            else
            {
                _snapshot = null;
                Items.Clear();
                Raise();
                Fail(read.Error!);
            }

            return;
        }

        var key = _snapshot = read.Value;
        TypeText = Strings.Format(Strings.ItemTypeAndLength, TypeName(key.Type), key.Length);
        TtlText = key.TimeToLive is { } left ? Strings.Format(Strings.ItemTtl, Seconds(left)) : Strings.ItemNoTtl;
        TextValue = key.Text is { } text ? Show(text) : string.Empty;
        SelectedItem = null;
        Items.Clear();
        foreach (var item in key.Items)
        {
            var position = key.Type switch
            {
                KeyKind.Hash => Cut(Show(item.Name ?? [])),
                KeyKind.SortedSet => item.Score?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty,
                _ => item.Index.ToString(CultureInfo.InvariantCulture),
            };
            Items.Add(new KeyItemViewModel(item, position, Cut(Show(item.Value ?? []))));
        }

        var notes = new List<string>();
        if (key.Type is KeyKind.Stream or KeyKind.Other)
        {
            notes.Add(Strings.ItemTypeReadOnly);
        }

        if ((key.Type == KeyKind.String && (key.Text is null || !Editable(key.Text))) || (key.Type != KeyKind.List && key.Items.Any(i => i.ReadOnly)) || key.Items.Any(i => !Editable(i.Value ?? [])))
        {
            notes.Add(Strings.ItemValueReadOnly);
        }

        if (ShowsItems && key.Length > key.Items.Count)
        {
            notes.Add(Strings.Format(Strings.ItemLoadedOf, key.Items.Count, key.Length));
        }

        if (key.Type == KeyKind.List && key.Length > LongList)
        {
            notes.Add(Strings.ItemLongList);
        }

        Notice = notes.Count == 0 ? null : string.Join(' ', notes);
        Raise();
        if (Mode == KeyEditMode.Delete)
        {
            await DeleteKeyAsync();
        }
    }

    [RelayCommand]
    private Task SaveTextAsync() => _snapshot is { Text: { } old } && ShowsText
        ? PreviewAsync(Change(KeyChangeKind.SetText) with { OldValue = old, NewValue = Bytes(TextValue) }, Strings.ItemChange, old, Bytes(TextValue))
        : Task.CompletedTask;

    [RelayCommand]
    private Task AddItemAsync()
    {
        if (!ShowsAddButton)
        {
            return Task.CompletedTask;
        }

        var value = Bytes(ItemText);
        var change = Type switch
        {
            KeyKind.Hash => Change(KeyChangeKind.HashAdd) with { Field = Bytes(FieldText), NewValue = value },
            KeyKind.Set => Change(KeyChangeKind.SetAdd) with { NewValue = value },
            _ => Change(KeyChangeKind.SortedSetAdd) with { NewValue = value, NewScore = Score() },
        };
        return PreviewAsync(change, Strings.ItemAdd, null, value);
    }

    [RelayCommand]
    private Task ChangeItemAsync()
    {
        if (Selected() is not { } item)
        {
            return Task.CompletedTask;
        }

        var value = Bytes(ItemText);
        var change = Type switch
        {
            KeyKind.Hash => Change(KeyChangeKind.HashSet) with { Field = item.Name, OldValue = item.Value, NewValue = value },
            KeyKind.List => Positioned(KeyChangeKind.ListSet, item) with { NewValue = value },
            KeyKind.SortedSet => Change(KeyChangeKind.SortedSetScore) with { OldValue = item.Value, OldScore = item.Score, NewScore = Score() },
            _ => null,
        };
        return change is null
            ? Refuse(Strings.ItemSetMembersNotChanged)
            : PreviewAsync(change, Strings.ItemChange, item.Value, Type == KeyKind.SortedSet ? item.Value : value);
    }

    [RelayCommand]
    private Task RemoveItemAsync()
    {
        if (Selected() is not { } item)
        {
            return Task.CompletedTask;
        }

        var change = Type switch
        {
            KeyKind.Hash => Change(KeyChangeKind.HashRemove) with { Field = item.Name, OldValue = item.Value },
            KeyKind.List => Positioned(KeyChangeKind.ListRemove, item),
            KeyKind.Set => Change(KeyChangeKind.SetRemove) with { OldValue = item.Value },
            _ => Change(KeyChangeKind.SortedSetRemove) with { OldValue = item.Value, OldScore = item.Score },
        };
        return PreviewAsync(change with { Length = _snapshot!.Length }, Strings.ItemRemove, item.Value, null);
    }

    [RelayCommand]
    private Task PushHeadAsync() => PushAsync(KeyChangeKind.ListPushHead, Strings.ItemPushHead);

    [RelayCommand]
    private Task PushTailAsync() => PushAsync(KeyChangeKind.ListPushTail, Strings.ItemPushTail);

    [RelayCommand]
    private Task SetExpiryAsync() =>
        long.TryParse(TtlSecondsText, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? PreviewAsync(Change(KeyChangeKind.SetExpiry) with { TtlSeconds = seconds }, Strings.ItemSetExpiry, null, null)
            : Refuse(Strings.ItemSecondsInvalid);

    [RelayCommand]
    private Task RemoveExpiryAsync() => PreviewAsync(Change(KeyChangeKind.RemoveExpiry), Strings.ItemRemoveExpiry, null, null);

    [RelayCommand]
    private Task DeleteKeyAsync() => _snapshot is null
        ? Task.CompletedTask
        : PreviewAsync(Change(KeyChangeKind.DeleteKey), Strings.ItemDeleteKey, null, null);

    [RelayCommand]
    private Task CreateAsync()
    {
        long? seconds = null;
        if (TtlSecondsText.Length > 0)
        {
            if (!long.TryParse(TtlSecondsText, NumberStyles.None, CultureInfo.InvariantCulture, out var typed) || typed <= 0)
            {
                return Refuse(Strings.ItemSecondsInvalid);
            }

            seconds = typed;
        }

        if (KeyName.Length == 0)
        {
            return Refuse(Strings.ItemKeyNameRequired);
        }

        var type = NewType;
        var value = Bytes(ItemText);
        var change = new KeyChange(_database, Bytes(KeyName), type, KeyChangeKind.Create)
        {
            Field = type == KeyKind.Hash ? Bytes(FieldText) : null,
            NewValue = value,
            NewScore = type == KeyKind.SortedSet ? Score() : null,
            TtlSeconds = seconds,
        };
        return PreviewAsync(change, Strings.ItemCreate, null, value);
    }

    private Task PushAsync(KeyChangeKind kind, string label)
    {
        if (!ShowsListButtons)
        {
            return Task.CompletedTask;
        }

        var value = Bytes(ItemText);
        return PreviewAsync(Change(kind) with { NewValue = value }, label, null, value);
    }

    private Task Refuse(string message)
    {
        Status = message;
        StatusIsError = true;
        return Task.CompletedTask;
    }

    private KeyItem? Selected() => SelectedItem?.Item is { ReadOnly: false } item && ShowsItems ? item : null;

    private KeyChange Change(KeyChangeKind kind) => new(_database, _key, Type, kind);

    // The neighbours as read go with the position, so that a concurrent change is refused (ADR-MDA-081).
    private KeyChange Positioned(KeyChangeKind kind, KeyItem item) => Change(kind) with
    {
        Index = item.Index,
        Length = _snapshot!.Length,
        OldValue = item.Value,
        Previous = _snapshot.Items.FirstOrDefault(i => i.Index == item.Index - 1)?.Value,
        Next = _snapshot.Items.FirstOrDefault(i => i.Index == item.Index + 1)?.Value,
    };

    private async Task PreviewAsync(KeyChange change, string operation, byte[]? before, byte[]? after)
    {
        DropConfirmation();
        var request = new KeyChangeRequest(SessionId, change);
        var preview = await Workspace.RunAsync<IPreviewKeyChangeUseCase, Result<KeyPreviewDto>>(
            uc => uc.ExecuteAsync(request, CancellationToken.None));
        if (preview.IsFailure)
        {
            Fail(preview.Error!);
            return;
        }

        var details = new List<string> { Strings.Format(Strings.ItemKeyOperation, operation, _database, Cut(Show(change.Key))) };
        if (before is not null)
        {
            details.Add(Strings.Format(Strings.ItemBefore, Cut(Show(before))));
        }

        if (after is not null)
        {
            details.Add(Strings.Format(Strings.ItemAfter, Cut(Show(after))));
        }

        if (change.NewScore is { } score)
        {
            details.Add(Strings.Format(Strings.ItemScoreLine, score.ToString("R", CultureInfo.InvariantCulture)));
        }

        if (change.Index is { } index)
        {
            details.Add(Strings.Format(Strings.ItemPositionLine, index));
        }

        if (preview.Value.KeyDisappears)
        {
            details.Add(Strings.ItemKeyWillDisappear);
        }
        else if (change.Kind == KeyChangeKind.SetExpiry)
        {
            details.Add(Strings.Format(Strings.ItemExpiryWarning, change.TtlSeconds));
        }
        else if (_snapshot?.TimeToLive is { } left && change.Kind != KeyChangeKind.RemoveExpiry)
        {
            details.Add(Strings.Format(Strings.ItemKeepsExpiry, Seconds(left)));
        }

        var confirmed = request with { ConfirmationToken = preview.Value.Confirmation.Token };
        Ask(
            preview.Value.Confirmation,
            details,
            token => Workspace.RunAsync<IApplyKeyChangeUseCase, Result<Unit>>(uc => uc.ExecuteAsync(confirmed, token)),
            preview.Value.KeyDisappears || change.Kind == KeyChangeKind.Create);
    }

    private double? Score() =>
        double.TryParse(ScoreText, NumberStyles.Float, CultureInfo.InvariantCulture, out var score) ? score : null;

    private void Raise()
    {
        foreach (var name in new[]
        {
            nameof(ShowsText), nameof(ShowsItems), nameof(ShowsField), nameof(ShowsScore), nameof(ShowsItemBox),
            nameof(ShowsListButtons), nameof(ShowsAddButton), nameof(ShowsDelete), nameof(ItemLabel),
        })
        {
            OnPropertyChanged(name);
        }
    }

    private static string TypeName(KeyKind kind) => kind switch
    {
        KeyKind.String => Strings.ItemTypeString,
        KeyKind.Hash => Strings.ItemTypeHash,
        KeyKind.List => Strings.ItemTypeList,
        KeyKind.Set => Strings.ItemTypeSet,
        KeyKind.SortedSet => Strings.ItemTypeSortedSet,
        var other => other.ToString(),
    };

    private static long Seconds(TimeSpan left) => (long)Math.Ceiling(left.TotalSeconds);

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static bool Editable(byte[] value) => Decode(value) is not null;

    private static string? Decode(byte[] value)
    {
        try
        {
            return StrictUtf8.GetString(value);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    // Binary data is shown as hexadecimal; the decision to edit looks at the bytes, not at this text.
    private static string Show(byte[] value) =>
        Decode(value) ?? "0x" + Convert.ToHexString(value.AsSpan(0, Math.Min(value.Length, ShownLength)));

    private static string Cut(string value) => value.Length <= ShownLength ? value : value[..ShownLength] + "…";
}
