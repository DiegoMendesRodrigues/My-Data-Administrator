using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Editing;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Preview;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>The modes of the value panel and "save value as" (ADR-MDA-078).</summary>
public sealed partial class ResultGridViewModel
{
    private const int SaveBlock = 1024 * 1024;

    private ValuePreviewViewModel? _preview;

    /// <summary>How the value panel shows the current cell.</summary>
    public ValuePreviewViewModel Preview => _preview ??= new ValuePreviewViewModel();

    /// <summary>Asks where to save; set by whoever creates the grid.</summary>
    internal IScriptFileService? Files { get; set; }

    /// <summary>Whether the current value can be saved to a file.</summary>
    public bool CanSaveValue => Files is not null && RawValue is not null;

    /// <summary>How far the saving of a large value is; empty when nothing is being saved.</summary>
    [ObservableProperty]
    private string _savingValueText = string.Empty;

    private object? RawValue => SelectedRow?.Raw is { } values && CurrentColumn >= 0 && CurrentColumn < values.Count ? values[CurrentColumn] : null;

    private void RefreshPreview()
    {
        Preview.Show(RawValue, CanEditValue);
        OnPropertyChanged(nameof(CanLoadValue));
        OnPropertyChanged(nameof(CanReplaceValue));
        LoadValueCommand.NotifyCanExecuteChanged();
        ReplaceValueCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanSaveValue));
        ExportValueCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Whether the current value was read only in part and can be read whole (ADR-MDA-094).</summary>
    public bool CanLoadValue => Editor is { CanEdit: true } && RawValue is TruncatedText;

    /// <summary>Whether the current binary value can be replaced by the content of a file.</summary>
    public bool CanReplaceValue => Files is not null && Editor?.CanReplaceBytes(SelectedRow?.Raw, CurrentColumn) == true;

    [RelayCommand(CanExecute = nameof(CanLoadValue), AllowConcurrentExecutions = false)]
    private async Task LoadValueAsync()
    {
        if (Editor is { } editor && SelectedRow?.Raw is { } raw)
        {
            await editor.LoadValueAsync(raw, CurrentColumn);
            RefreshValueEdit();
        }
    }

    [RelayCommand(CanExecute = nameof(CanReplaceValue), AllowConcurrentExecutions = false)]
    private async Task ReplaceValueAsync()
    {
        var (editor, raw, column) = (Editor, SelectedRow?.Raw, CurrentColumn);
        if (editor is null || raw is null || Files is not { } files || await files.PickValueFileAsync(CancellationToken.None) is not { } path)
        {
            return;
        }

        try
        {
            // The size is looked at before the file is read.
            if (new FileInfo(path).Length > EditLimits.MaxLobBytes)
            {
                UserNotices.Post(true, Strings.ErrorValueTooLarge);
                return;
            }

            editor.SetCellBytes(raw, column, await File.ReadAllBytesAsync(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            UserNotices.Post(true, Strings.Format(Strings.ValueReadFailed, ex.Message));
        }
    }

    /// <summary>Writes the value of the current cell to a file, byte for byte.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveValue), AllowConcurrentExecutions = false)]
    private async Task ExportValueAsync()
    {
        if (RawValue is not { } value || Files is not { } files)
        {
            return;
        }

        var name = (CurrentColumn < Columns.Count ? Columns[CurrentColumn] : "value") + "." + Preview.SuggestedExtension;
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }

        if (await files.PickReportFileAsync(name, Preview.SuggestedExtension, CancellationToken.None) is not { } path)
        {
            return;
        }

        var bytes = value as byte[] ?? Encoding.UTF8.GetBytes(value switch
        {
            string text => text,
            DateTime date => date.ToString("O", CultureInfo.InvariantCulture),
            DateTimeOffset offset => offset.ToString("O", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty,
        });
        var progress = new Progress<long>(written => SavingValueText = written < bytes.Length
            ? Strings.Format(Strings.ValueSaving, ValuePreviewViewModel.SizeText(written), ValuePreviewViewModel.SizeText(bytes.Length))
            : string.Empty);
        try
        {
            await Task.Run(() => WriteAsync(path, bytes, progress));
            UserNotices.Post(false, Strings.Format(Strings.ValueSaved, path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            UserNotices.Post(true, Strings.Format(Strings.ValueSaveFailed, ex.Message));
        }
        finally
        {
            SavingValueText = string.Empty;
        }
    }

    private static async Task WriteAsync(string path, byte[] bytes, IProgress<long> progress)
    {
        using var file = new AtomicFile(path);
        await using (var stream = new FileStream(file.TemporaryPath, FileMode.CreateNew, FileAccess.Write))
        {
            for (var offset = 0; offset < bytes.Length; offset += SaveBlock)
            {
                await stream.WriteAsync(bytes.AsMemory(offset, Math.Min(SaveBlock, bytes.Length - offset)));
                if (bytes.Length > SaveBlock)
                {
                    progress.Report(Math.Min(offset + SaveBlock, bytes.Length));
                }
            }
        }

        file.Commit();
    }
}
