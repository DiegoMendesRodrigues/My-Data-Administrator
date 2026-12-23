using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.TableDesigner;

/// <summary>
/// Editing a table that exists (ADR-MDA-062): the screen starts with what the table has, and only what the user changes or
/// removes becomes a change. A line left as it was never becomes a command.
/// </summary>
public sealed partial class TableDesignerViewModel
{
    private readonly List<object> _loaded = [];

    private IReadOnlyList<SchemaWarning> _warnings = [];

    // What the screen refuses, because the command would lose something the screen does not show.
    private IEnumerable<string> Risks()
    {
        if (_existing is not { } table || Profile is null)
        {
            yield break;
        }

        bool Warned(string name, params string[] codes) => _warnings.Any(w => codes.Contains(w.Code)
            && (w.Target == $"{table.Name}.{name}" || w.Target == $"{table.Schema}.{table.Name}.{name}"));
        var changes = Changes(table, Drawn(table));
        foreach (var alter in changes.OfType<AlterColumnChange>().Where(a => Warned(a.Before.Name, "schema.column_extra", "schema.computed_column")))
        {
            yield return Strings.Format(Strings.DesignerColumnLocked, alter.Before.Name);
        }

        foreach (var index in changes.OfType<CreateIndexChange>().Where(c => Warned(c.Index.Name, "schema.partial_index")))
        {
            yield return Strings.Format(Strings.DesignerIndexLocked, index.Index.Name);
        }

        var targets = _tables.Where(t => t.Name != table.Name).SelectMany(t => t.ForeignKeys).Where(f => f.ReferencedTable == table.Name).ToList();
        foreach (var columns in changes.OfType<DropPrimaryKeyChange>().Select(c => c.Key.Columns).Concat(changes.OfType<DropUniqueChange>().Select(c => c.Key.Columns)))
        {
            if (targets.Any(f => new HashSet<string>(f.ReferencedColumns).SetEquals(columns)))
            {
                yield return Strings.Format(Strings.DesignerKeyReferenced, string.Join(", ", columns));
            }
        }
    }

    /// <summary>Foreign keys of other tables that point here; only to look at.</summary>
    public ObservableCollection<string> References { get; } = [];

    /// <summary>Triggers of the table.</summary>
    public ObservableCollection<MetadataNodeViewModel> Triggers { get; } = [];

    /// <summary>The selected trigger.</summary>
    [ObservableProperty]
    private MetadataNodeViewModel? _selectedTrigger;

    /// <summary>Text of the button that confirms the script.</summary>
    public string ConfirmText => IsNewTable ? Strings.DesignerConfirm : Strings.DesignerConfirmChanges;

    /// <summary>Writes the script of the selected trigger in the SQL editor.</summary>
    [RelayCommand]
    private async Task OpenTriggerAsync()
    {
        if (SelectedTrigger is { } trigger)
        {
            await Workspace.GenerateSqlAsync(trigger, null);
            _workspaces.Activate(Workspace);
        }
    }

    private async Task LoadTriggersAsync()
    {
        if (_existingNode is null)
        {
            return;
        }

        await _existingNode.EnsureLoadedAsync();
        Triggers.Clear();
        foreach (var trigger in _existingNode.Children.Where(c => c.Object.Kind == DatabaseObjectKind.Trigger))
        {
            Triggers.Add(trigger);
        }
    }

    // Each line remembers what it was, to tell what the user changed.
    private void Populate()
    {
        if (_existing is not { } table)
        {
            return;
        }

        _loaded.Clear();
        foreach (var column in table.Columns)
        {
            var (type, length) = SplitType(column.NativeType);
            var row = new DesignColumn
            {
                Name = column.Name,
                Type = type,
                NotNull = !column.IsNullable,
                AutoIncrement = column.IsIdentity,
                DefaultValue = column.DefaultValue ?? string.Empty,
                PrimaryKey = table.PrimaryKey?.Columns.Contains(column.Name) == true,
            };
            row.Length = length;
            row.Origin = column;
            row.LoadedType = row.FullType;
            row.LoadedDefault = row.DefaultValue;
            Columns.Add(row);
        }

        foreach (var key in table.UniqueKeys)
        {
            var row = new DesignKey { Name = key.Name ?? string.Empty, Columns = string.Join(", ", key.Columns) };
            row.Origin = key;
            Keys.Add(row);
        }

        foreach (var check in table.Checks)
        {
            var row = new DesignKey { Kind = "CHECK", Name = check.Name ?? string.Empty, Columns = check.Expression };
            row.Origin = check;
            Keys.Add(row);
        }

        foreach (var key in table.ForeignKeys)
        {
            ForeignKeys.Add(new DesignForeignKey
            {
                Name = key.Name ?? string.Empty,
                Columns = string.Join(", ", key.Columns),
                ReferencedTable = key.ReferencedTable,
                ReferencedColumns = string.Join(", ", key.ReferencedColumns),
                ReferencedChoices = ColumnsOf(key.ReferencedTable),
                OnDelete = key.OnDelete,
                OnUpdate = key.OnUpdate,
                Origin = key,
            });
        }

        foreach (var index in table.Indexes)
        {
            Indexes.Add(new DesignIndex { Name = index.Name, Columns = string.Join(", ", index.Columns), Unique = index.IsUnique, Origin = index });
        }

        _loaded.AddRange(Keys.Select(k => k.Origin!).Concat(ForeignKeys.Select(k => k.Origin!)).Concat(Indexes.Select(i => i.Origin!)));
        References.Clear();
        foreach (var reference in _tables.SelectMany(t => t.ForeignKeys.Where(f => f.ReferencedTable == table.Name)
            .Select(f => $"{t.Name} ({string.Join(", ", f.Columns)}) → {string.Join(", ", f.ReferencedColumns)}")))
        {
            References.Add(reference);
        }

        Renumber();
        UpdateChoices();
    }

    // "varchar(255)" goes to the type and the length; anything else stays whole, and joins the list of types.
    private (string Type, string Length) SplitType(string native)
    {
        var open = native.IndexOf('(', StringComparison.Ordinal);
        if (open > 0 && native.EndsWith(')')
            && Profile?.Types.FirstOrDefault(t => t.Equals(native[..open].Trim(), StringComparison.OrdinalIgnoreCase)) is { } known)
        {
            return (known, native[(open + 1)..^1]);
        }

        return (Profile?.Types.FirstOrDefault(t => t.Equals(native, StringComparison.OrdinalIgnoreCase)) ?? native, string.Empty);
    }

    // What the user changed, in an order the database accepts: what depends on columns goes first and comes back last.
    private List<ISchemaChange> Changes(SchemaTable existing, SchemaTable drawn)
    {
        var rows = Columns.Where(c => c.Origin is not null).ToList();
        var renames = rows.Where(r => r.Name.Trim().Length > 0 && r.Name.Trim() != r.Origin!.Name).ToDictionary(r => r.Origin!.Name, r => r.Name.Trim());
        IEnumerable<string> Now(IEnumerable<string> columns) => columns.Select(c => renames.GetValueOrDefault(c, c));

        // Lines still as they were loaded: a renamed column alone does not count, the database carries it along.
        var kept = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var row in Keys.Where(k => k.Origin is not null))
        {
            var same = row.Origin switch
            {
                SchemaKey k => !row.IsCheck && row.Name.Trim() == (k.Name ?? string.Empty) && Split(row.Columns).SequenceEqual(Now(k.Columns)),
                SchemaCheck c => row.IsCheck && row.Name.Trim() == (c.Name ?? string.Empty) && row.Columns == c.Expression,
                _ => false,
            };
            if (same)
            {
                kept.Add(row);
            }
        }

        foreach (var row in ForeignKeys.Where(f => f.Origin is not null))
        {
            var key = (SchemaForeignKey)row.Origin!;
            if (row.Name.Trim() == (key.Name ?? string.Empty) && row.ReferencedTable == key.ReferencedTable && row.OnDelete == key.OnDelete
                && row.OnUpdate == key.OnUpdate && Split(row.Columns).SequenceEqual(Now(key.Columns))
                && Split(row.ReferencedColumns).SequenceEqual(key.ReferencedColumns))
            {
                kept.Add(row);
            }
        }

        foreach (var row in Indexes.Where(i => i.Origin is not null))
        {
            var index = (SchemaIndex)row.Origin!;
            if (row.Name.Trim() == index.Name && row.Unique == index.IsUnique && Split(row.Columns).SequenceEqual(Now(index.Columns)))
            {
                kept.Add(row);
            }
        }

        var keptOrigins = new HashSet<object>(
            Keys.Where(kept.Contains).Select(k => k.Origin!)
                .Concat(ForeignKeys.Where(kept.Contains).Select(k => k.Origin!))
                .Concat(Indexes.Where(kept.Contains).Select(i => i.Origin!)),
            ReferenceEqualityComparer.Instance);
        var gone = _loaded.Where(o => !keptOrigins.Contains(o)).ToList();
        var changes = new List<ISchemaChange>();
        changes.AddRange(gone.OfType<SchemaForeignKey>().Select(k => new DropForeignKeyChange(existing, k)));
        changes.AddRange(gone.OfType<SchemaIndex>().Select(i => new DropIndexChange(existing, i)));
        changes.AddRange(gone.OfType<SchemaKey>().Select(k => new DropUniqueChange(existing, k)));
        changes.AddRange(gone.OfType<SchemaCheck>().Select(c => new DropCheckChange(existing, c)));

        var before = existing.PrimaryKey?.Columns ?? [];
        var after = drawn.PrimaryKey?.Columns ?? [];
        var primaryChanged = !new HashSet<string>(Now(before)).SetEquals(after);
        if (primaryChanged && existing.PrimaryKey is { } old)
        {
            changes.Add(new DropPrimaryKeyChange(existing, old));
        }

        var present = rows.Select(r => r.Origin!.Name).ToHashSet(StringComparer.Ordinal);
        changes.AddRange(existing.Columns.Where(c => !present.Contains(c.Name)).Select(c => new DropColumnChange(existing, c)));
        changes.AddRange(renames.Select(r => new RenameColumnChange(existing, r.Key, r.Value)));
        foreach (var row in rows)
        {
            var original = row.Origin!;
            var typeChanged = row.FullType != row.LoadedType;
            var defaultChanged = row.DefaultValue != row.LoadedDefault;
            if (typeChanged || defaultChanged || row.NotNull == original.IsNullable)
            {
                var start = original with { Name = renames.GetValueOrDefault(original.Name, original.Name) };
                var to = start with
                {
                    NativeType = typeChanged ? row.FullType : original.NativeType,
                    IsNullable = !row.NotNull,
                    DefaultValue = defaultChanged ? (string.IsNullOrWhiteSpace(row.DefaultValue) ? null : row.DefaultValue.Trim()) : original.DefaultValue,
                };
                changes.Add(new AlterColumnChange(existing, start, to, typeChanged || (row.NotNull && original.IsNullable)));
            }
        }

        var added = Columns.Where(c => c.Origin is null).Select(c => c.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        changes.AddRange(drawn.Columns.Where(c => added.Contains(c.Name)).Select(c => new AddColumnChange(existing, c)));
        if (primaryChanged && drawn.PrimaryKey is { } primary)
        {
            changes.Add(new AddPrimaryKeyChange(existing, primary));
        }

        // Only the lines that are new or changed: the ones kept are not created again.
        var uniques = Columns.Where(c => c.Unique && c.Name.Trim().Length > 0).Select(c => new SchemaKey(null, [c.Name.Trim()]))
            .Concat(Keys.Where(k => !k.IsCheck && !kept.Contains(k) && IsComplete(k)).Select(k => new SchemaKey(Optional(k.Name), Split(k.Columns))));
        changes.AddRange(uniques.Select(k => new AddUniqueChange(existing, k)));
        changes.AddRange(Keys.Where(k => k.IsCheck && !kept.Contains(k) && IsComplete(k))
            .Select(k => new AddCheckChange(existing, new SchemaCheck(Optional(k.Name), k.Columns.Trim()))));
        changes.AddRange(ForeignKeys.Where(f => !kept.Contains(f) && IsComplete(f)).Select(f => new AddForeignKeyChange(existing, new SchemaForeignKey(
            Optional(f.Name), Split(f.Columns), existing.Schema, f.ReferencedTable.Trim(), Split(f.ReferencedColumns), f.OnDelete, f.OnUpdate))));
        changes.AddRange(Indexes.Where(i => !kept.Contains(i) && IsComplete(i))
            .Select(i => new CreateIndexChange(existing, new SchemaIndex(i.Name.Trim(), Split(i.Columns), i.Unique))));
        return changes;
    }
}
