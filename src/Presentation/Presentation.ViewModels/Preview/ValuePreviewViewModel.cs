using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Preview;

/// <summary>How the value panel shows the current value.</summary>
public enum ValueViewMode
{
    /// <summary>Plain text (the box that also edits).</summary>
    Text,

    /// <summary>Indented JSON, read only.</summary>
    Json,

    /// <summary>Indented XML, read only.</summary>
    Xml,

    /// <summary>Hexadecimal.</summary>
    Hex,

    /// <summary>Picture.</summary>
    Image,

    /// <summary>Type and size of a document that is only saved (PDF, Office, zip).</summary>
    Document,
}

/// <summary>
/// The modes of the value panel (ADR-MDA-078): the content is recognised by its first bytes, formatted away from the UI thread
/// when it is large, and never changed. What is edited is always the original value.
/// </summary>
public sealed partial class ValuePreviewViewModel : ViewModelBase
{
    // Larger values are analysed on the thread pool.
    private const int BackgroundThreshold = 256 * 1024;

    private object? _value;
    private bool _editable;
    private Analysis _analysis = new(ContentKind.Binary, false, null, null, null, null);
    private int _version;

    /// <summary>The selected mode.</summary>
    [ObservableProperty]
    private ValueViewMode _mode;

    /// <summary>The read-only text of the selected mode.</summary>
    [ObservableProperty]
    private string _previewText = string.Empty;

    /// <summary>Bytes of the picture to draw; <c>null</c> when there is none or it is refused.</summary>
    [ObservableProperty]
    private byte[]? _imageData;

    /// <summary>Type, size and dimensions of the value; empty for ordinary values.</summary>
    [ObservableProperty]
    private string _info = string.Empty;

    /// <summary>Why something cannot be shown; <c>null</c> when nothing is wrong.</summary>
    [ObservableProperty]
    private string? _notice;

    /// <summary>Whether a large value is still being prepared, after half a second.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>The preparation of the current value; tests wait on it.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>Whether there is a choice of modes to show.</summary>
    public bool HasModes => _value is byte[] || (_value is string && (_analysis.Json is not null || _analysis.Xml is not null || _analysis.IsLarge));

    /// <summary>Whether plain text can be chosen.</summary>
    public bool HasText => _value is not byte[] || _analysis.Text is not null;

    /// <summary>Whether JSON can be chosen.</summary>
    public bool HasJson => _analysis.Json is not null;

    /// <summary>Whether XML can be chosen.</summary>
    public bool HasXml => _analysis.Xml is not null;

    /// <summary>Whether hexadecimal can be chosen.</summary>
    public bool HasHex => _value is byte[] or string;

    /// <summary>Whether the picture can be chosen.</summary>
    public bool HasImage => ContentDetector.IsImage(_analysis.Kind) && _value is byte[];

    /// <summary>Whether the type and size of a document can be chosen.</summary>
    public bool HasDocument => _value is byte[] && _analysis.Kind is ContentKind.Pdf or ContentKind.Office or ContentKind.Zip;

    /// <summary>Whether the box that edits the value shows.</summary>
    public bool ShowsBox => _value is byte[]? Mode == ValueViewMode.Hex && _editable : Mode == ValueViewMode.Text;

    /// <summary>Whether the read-only text shows.</summary>
    public bool ShowsPreviewText => !ShowsBox && Mode is ValueViewMode.Text or ValueViewMode.Json or ValueViewMode.Xml or ValueViewMode.Hex;

    /// <summary>Whether the picture shows.</summary>
    public bool ShowsImage => Mode == ValueViewMode.Image;

    /// <summary>Whether a document that is only saved shows.</summary>
    public bool ShowsDocument => Mode == ValueViewMode.Document;

    /// <summary>Whether plain text is selected.</summary>
    public bool IsText => Mode == ValueViewMode.Text;

    /// <summary>Whether JSON is selected.</summary>
    public bool IsJson => Mode == ValueViewMode.Json;

    /// <summary>Whether XML is selected.</summary>
    public bool IsXml => Mode == ValueViewMode.Xml;

    /// <summary>Whether hexadecimal is selected.</summary>
    public bool IsHex => Mode == ValueViewMode.Hex;

    /// <summary>Whether the picture is selected.</summary>
    public bool IsImage => Mode == ValueViewMode.Image;

    /// <summary>Whether the document is selected.</summary>
    public bool IsDocument => Mode == ValueViewMode.Document;

    /// <summary>The value shown.</summary>
    public object? Value => _value;

    /// <summary>The extension to suggest when saving, from the detected type.</summary>
    public string SuggestedExtension => _value is byte[]? _analysis.Kind == ContentKind.Binary && _analysis.Text is not null ? TextExtension : ContentDetector.Extension(_analysis.Kind)
        : TextExtension;

    private string TextExtension => _analysis.Json is not null ? "json" : _analysis.Xml is not null ? "xml" : "txt";

    /// <summary>Shows <paramref name="value"/>, choosing the mode that fits it; the previous preparation is dropped.</summary>
    public void Show(object? value, bool editable)
    {
        if (ReferenceEquals(value, _value) && editable == _editable)
        {
            return;
        }

        var sameValue = ReferenceEquals(value, _value);
        _value = value;
        _editable = editable;
        if (sameValue)
        {
            Raise();
            return;
        }

        var version = ++_version;
        IsBusy = false;
        var length = value switch { byte[] b => b.Length, string s => s.Length, _ => 0 };
        if (length <= BackgroundThreshold)
        {
            Apply(Analyze(value));
            Loading = Task.CompletedTask;
            return;
        }

        // Until the analysis ends the value shows as plain.
        Apply(new Analysis(ContentKind.Binary, true, null, null, null, null));
        Loading = LoadAsync(value, version);
    }

    /// <summary>Leaves the formatted views for the one that edits.</summary>
    public void ShowForEditing() => Mode = _value is byte[]? ValueViewMode.Hex : ValueViewMode.Text;

    /// <summary>Tells why the picture could not be drawn.</summary>
    public void ImageFailed() => Notice = Strings.ValueImageInvalid;

    [RelayCommand]
    private void SetMode(ValueViewMode mode) => Mode = mode;

    private async Task LoadAsync(object? value, int version)
    {
        var work = Task.Run(() => Analyze(value));
        if (await Task.WhenAny(work, Task.Delay(500)) != work && version == _version)
        {
            IsBusy = true;
        }

        var analysis = await work;
        if (version == _version)
        {
            IsBusy = false;
            Apply(analysis);
        }
    }

    private static Analysis Analyze(object? value)
    {
        switch (value)
        {
            case byte[] bytes:
                var kind = ContentDetector.Detect(bytes);
                var text = ContentDetector.IsImage(kind) || kind is ContentKind.Pdf or ContentKind.Office or ContentKind.Zip
                    ? null
                    : TextFormats.Decode(bytes);
                return new Analysis(
                    kind, bytes.Length > TextFormats.MaxHexBytes, text,
                    text is null ? null : TextFormats.Json(text), text is null ? null : TextFormats.Xml(text),
                    ContentDetector.ReadImageSize(bytes));
            case string s:
                return new Analysis(ContentKind.Binary, s.Length > TextFormats.MaxTextLength, s, TextFormats.Json(s), TextFormats.Xml(s), null);
            default:
                return new Analysis(ContentKind.Binary, false, null, null, null, null);
        }
    }

    private void Apply(Analysis analysis)
    {
        _analysis = analysis;
        var auto = _value switch
        {
            byte[] when ContentDetector.IsImage(analysis.Kind) => ValueViewMode.Image,
            byte[] when analysis.Kind is ContentKind.Pdf or ContentKind.Office or ContentKind.Zip => ValueViewMode.Document,
            byte[] or string when analysis.Json is not null => ValueViewMode.Json,
            byte[] or string when analysis.Xml is not null => ValueViewMode.Xml,
            byte[] => ValueViewMode.Hex,
            _ => ValueViewMode.Text,
        };

        if (Mode == auto)
        {
            Refresh();
        }
        else
        {
            Mode = auto;
        }
    }

    partial void OnModeChanged(ValueViewMode value) => Refresh();

    private void Refresh()
    {
        Notice = null;
        ImageData = null;
        Info = Describe();
        PreviewText = string.Empty;
        if (_value is byte[] bytes)
        {
            if (Mode == ValueViewMode.Image)
            {
                if (bytes.Length > ContentDetector.MaxDisplayBytes || (_analysis.Size is { } big && big.Pixels > ContentDetector.MaxPixels))
                {
                    Notice = Strings.ValueImageTooLarge;
                }
                else if (_analysis.Size is null)
                {
                    Notice = Strings.ValueImageInvalid;
                }
                else
                {
                    ImageData = bytes;
                }
            }
            else if (Mode == ValueViewMode.Hex && !_editable)
            {
                PreviewText = TextFormats.Hex(bytes);
            }
        }
        else if (_value is string s && Mode == ValueViewMode.Hex)
        {
            PreviewText = TextFormats.Hex(Encoding.UTF8.GetBytes(s.Length > TextFormats.MaxHexBytes ? s[..TextFormats.MaxHexBytes] : s));
        }

        PreviewText = Mode switch
        {
            ValueViewMode.Json => _analysis.Json ?? string.Empty,
            ValueViewMode.Xml => _analysis.Xml ?? string.Empty,
            ValueViewMode.Text when _value is byte[] => _analysis.Text ?? string.Empty,
            _ => PreviewText,
        };
        Raise();
    }

    private void Raise()
    {
        foreach (var name in new[]
        {
            nameof(Value), nameof(HasModes), nameof(HasText), nameof(HasJson), nameof(HasXml), nameof(HasHex), nameof(HasImage),
            nameof(HasDocument), nameof(ShowsBox), nameof(ShowsPreviewText), nameof(ShowsImage), nameof(ShowsDocument),
            nameof(IsText), nameof(IsJson), nameof(IsXml), nameof(IsHex), nameof(IsImage), nameof(IsDocument),
        })
        {
            OnPropertyChanged(name);
        }
    }

    private string Describe()
    {
        if (_value is not byte[] bytes)
        {
            return string.Empty;
        }

        var kind = _analysis.Kind switch
        {
            ContentKind.Binary => _analysis.Text is null ? Strings.ValueKindBinary : Strings.ValueKindText,
            ContentKind.Office => "Office",
            ContentKind.Zip => "ZIP",
            var k => k.ToString().ToUpperInvariant(),
        };
        var text = Strings.Format(Strings.ValueInfo, kind, SizeText(bytes.Length));
        return _analysis.Size is { } size && ContentDetector.IsImage(_analysis.Kind)
            ? text + " · " + string.Create(CultureInfo.CurrentCulture, $"{size.Width} × {size.Height} px")
            : text;
    }

    /// <summary>A size in bytes, KB or MB.</summary>
    public static string SizeText(long bytes) => bytes switch
    {
        < 1024 => string.Create(CultureInfo.CurrentCulture, $"{bytes} B"),
        < 1024 * 1024 => string.Create(CultureInfo.CurrentCulture, $"{bytes / 1024.0:0.#} KB"),
        _ => string.Create(CultureInfo.CurrentCulture, $"{bytes / (1024.0 * 1024):0.#} MB"),
    };

    private sealed record Analysis(ContentKind Kind, bool IsLarge, string? Text, string? Json, string? Xml, ImageSize? Size);
}
