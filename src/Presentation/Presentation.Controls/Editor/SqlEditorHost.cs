using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Search;
using AvaloniaEdit.TextMate;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Editor;
using TextMateSharp.Grammars;
using TextMateSharp.Registry;

namespace MyDataAdministrator.Presentation.Controls.Editor;

/// <summary>How the SQL editor is currently shown (RNF-MDA-005).</summary>
public enum SqlEditorMode
{
    /// <summary>AvaloniaEdit with TextMate highlighting.</summary>
    Highlighted,

    /// <summary>AvaloniaEdit without highlighting (the native regex library did not load).</summary>
    Plain,

    /// <summary>A plain <see cref="TextBox"/> over the same document.</summary>
    TextBox,
}

/// <summary>
/// Hosts the SQL editor and degrades when a component fails: first without highlighting, then to a
/// <see cref="TextBox"/> over the same <see cref="IEditorDocument"/>, so the user never loses the text
/// (RNF-MDA-005). Ctrl+Enter (selection or current statement) and F5 (selection or script) run the command (RF-MDA-022).
/// </summary>
public sealed class SqlEditorHost : UserControl
{
    /// <summary>The document to edit.</summary>
    public static readonly StyledProperty<IEditorDocument?> DocumentProperty =
        AvaloniaProperty.Register<SqlEditorHost, IEditorDocument?>(nameof(Document));

    /// <summary>Command run by Ctrl+Enter and F5.</summary>
    public static readonly StyledProperty<ICommand?> ExecuteCommandProperty =
        AvaloniaProperty.Register<SqlEditorHost, ICommand?>(nameof(ExecuteCommand));

    /// <summary>Where Ctrl+Space gets its suggestions.</summary>
    public static readonly StyledProperty<IEditorCompletionSource?> CompletionSourceProperty =
        AvaloniaProperty.Register<SqlEditorHost, IEditorCompletionSource?>(nameof(CompletionSource));

    /// <summary>Hint shown while the document is empty.</summary>
    public static readonly StyledProperty<string?> HintProperty =
        AvaloniaProperty.Register<SqlEditorHost, string?>(nameof(Hint));

    private static readonly FontFamily EditorFont =
        new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");

    private readonly Grid _layout = new() { RowDefinitions = new RowDefinitions("Auto,*") };
    private readonly Button _breakButton = new() { IsVisible = false, Margin = new Thickness(8, 0, 0, 4), VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _banner = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(0, 0, 0, 4), Opacity = 0.8 };
    private readonly TextBlock _hint = new() { IsHitTestVisible = false, Opacity = 0.5, Margin = new Thickness(6, 3), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid _surface = new();
    private TextEditor? _editor;
    private MultiCaret? _carets;
    private TextBox? _box;
    private TextMate.Installation? _installation;
    private bool _largeDocument;
    private bool _longLine;
    private SearchPanel? _search;
    private RegistryOptions? _registry;
    private IEditorDocument? _document;
    private CompletionWindow? _completionWindow;
    private bool _syncing;
    private bool _wasEmpty = true;

    /// <summary>Creates the host.</summary>
    public SqlEditorHost()
    {
        EditorLocalization.Apply();
        _breakButton.Content = Strings.EditorBreakLines;
        _breakButton.Click += (_, _) => BreakLongLinesCommand?.Execute(null);
        var bannerBar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(_breakButton, 1);
        bannerBar.Children.Add(_banner);
        bannerBar.Children.Add(_breakButton);
        Grid.SetRow(bannerBar, 0);
        Grid.SetRow(_surface, 1);
        _layout.Children.Add(bannerBar);
        _layout.Children.Add(_surface);
        Content = _layout;
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
    }

    /// <summary>Test hook: makes the given stage fail as if its component were unavailable.</summary>
    internal Func<SqlEditorMode, bool>? FaultInjector { get; set; }

    /// <summary>
    /// Characters above which highlighting is switched off (ADR-MDA-001, large documents): 2 Mi is about 2 MB of
    /// SQL. The TextMate tokenizer runs in the background and takes about 20 s of one CPU core per MB (measured
    /// on Windows: 1 MB in 19 s, 5 MB in 95 s, 10 MB and above not done in 3 minutes), so beyond a couple of MB
    /// the colors arrive too late to be worth the CPU. Measurements are in <c>docs/plano/Fase-3-aceite-editor.md</c>.
    /// </summary>
    public const int DefaultHighlightLimit = 2 * 1024 * 1024;

    /// <summary>
    /// Characters in a single line above which the editor turns read-only and wraps the line. Typing in one very
    /// long line gets slower with its length (measured: about 0.25 ms per 1,000 characters per key, 45 ms at
    /// 100,000; 1 MB in one line takes 300 ms per key and about 500 MB, 30 MB when wrapped), so beyond this the
    /// text is still shown, copied, saved and executed, but not edited.
    /// </summary>
    public const int DefaultLongLineLimit = 100_000;

    /// <summary>Property of <see cref="BreakLongLinesCommand"/>.</summary>
    public static readonly StyledProperty<ICommand?> BreakLongLinesCommandProperty =
        AvaloniaProperty.Register<SqlEditorHost, ICommand?>(nameof(BreakLongLinesCommand));

    /// <summary>Action offered next to the long-line notice: breaks the very long lines so the text can be edited again.</summary>
    public ICommand? BreakLongLinesCommand
    {
        get => GetValue(BreakLongLinesCommandProperty);
        set => SetValue(BreakLongLinesCommandProperty, value);
    }

    /// <summary>The line length above which the editor is read-only.</summary>
    internal int LongLineLimit { get; set; } = DefaultLongLineLimit;

    /// <summary>Whether a very long line put the editor in read-only, wrapped mode.</summary>
    public bool IsLongLine => _longLine;

    /// <summary>The size above which the text is shown without highlighting.</summary>
    internal int HighlightLimit { get; set; } = DefaultHighlightLimit;

    /// <summary>The document to edit.</summary>
    public IEditorDocument? Document
    {
        get => GetValue(DocumentProperty);
        set => SetValue(DocumentProperty, value);
    }

    /// <summary>Command run by Ctrl+Enter and F5.</summary>
    public ICommand? ExecuteCommand
    {
        get => GetValue(ExecuteCommandProperty);
        set => SetValue(ExecuteCommandProperty, value);
    }

    /// <summary>Where Ctrl+Space gets its suggestions.</summary>
    public IEditorCompletionSource? CompletionSource
    {
        get => GetValue(CompletionSourceProperty);
        set => SetValue(CompletionSourceProperty, value);
    }

    /// <summary>Hint shown while the document is empty.</summary>
    public string? Hint
    {
        get => GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    /// <summary>How the editor is shown now.</summary>
    public SqlEditorMode Mode { get; private set; } = SqlEditorMode.Highlighted;

    /// <summary>The element that holds keyboard focus (the text area, or the text box in simple mode).</summary>
    public InputElement? FocusTarget => (InputElement?)_editor?.TextArea ?? _box;

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DocumentProperty)
        {
            Bind(change.GetNewValue<IEditorDocument?>());
        }
        else if (change.Property == HintProperty)
        {
            _hint.Text = change.GetNewValue<string?>();
        }
        else if (change.Property == BreakLongLinesCommandProperty)
        {
            UpdateBreakButton();
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ReleaseEditor();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_surface.Children.Count == 0 && _document is not null)
        {
            Build();
        }
    }

    private void Bind(IEditorDocument? document)
    {
        if (_document is not null)
        {
            _document.Changed -= OnDocumentChanged;
            if (_document is IBookmarkableDocument previous)
            {
                previous.MarksChanged -= OnMarksChanged;
            }
        }

        ReleaseEditor();
        _document = document;
        if (document is null)
        {
            return;
        }

        document.Changed += OnDocumentChanged;
        if (document is IBookmarkableDocument marked)
        {
            marked.MarksChanged += OnMarksChanged;
        }

        _wasEmpty = document.Length == 0;
        _hint.IsVisible = _wasEmpty;
        if (TopLevel.GetTopLevel(this) is not null)
        {
            Build();
        }
    }

    private void OnMarksChanged(object? sender, EventArgs e)
    {
        AddBookmarkMargin();
        _editor?.TextArea.LeftMargins.OfType<BookmarkMargin>().FirstOrDefault()?.InvalidateVisual();
    }

    // Only files of a project have the margin of bookmarks.
    private void AddBookmarkMargin()
    {
        if (_editor is { } editor && _document is IBookmarkableDocument { MarksEnabled: true } marked
            && !editor.TextArea.LeftMargins.OfType<BookmarkMargin>().Any())
        {
            editor.TextArea.LeftMargins.Insert(0, new BookmarkMargin(marked));
        }
    }

    private void Build()
    {
        if (_document is not AvaloniaEditDocument document)
        {
            ShowTextBox(banner: null);
            return;
        }

        try
        {
            ShowEditor(document);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ReleaseEditor();
            ShowTextBox(Strings.EditorSimplified);
        }
    }

    private void ShowEditor(AvaloniaEditDocument document)
    {
        if (FaultInjector?.Invoke(SqlEditorMode.Plain) == true)
        {
            throw new InvalidOperationException("Injected editor failure.");
        }

        var editor = new SqlTextEditor
        {
            Document = document.Document,
            ShowLineNumbers = true,
            FontFamily = EditorFont,
            FontSize = 13,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        AutomationProperties.SetName(editor.TextArea, "SQL");
        document.Attach(editor.TextArea);
        _carets = new MultiCaret(editor.TextArea);
        editor.TextArea.AddHandler(KeyDownEvent, OnSnippetKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _search = SearchPanel.Install(editor);
        _editor = editor;
        AddBookmarkMargin();
        _surface.Children.Clear();
        _surface.Children.Add(editor);
        _surface.Children.Add(_hint);

        // The hint starts after the line-number gutter instead of being drawn over it.
        editor.LayoutUpdated += (_, _) => PositionHint(editor);

        _longLine = false;
        UpdateBreakButton();
        if (LongestLine(document.Document, 0, document.Length) > LongLineLimit)
        {
            EnterLongLine(editor, document.Document);
        }

        if (document.Length > HighlightLimit)
        {
            ShowPlainBecauseLarge();
            return;
        }

        try
        {
            InstallHighlighting(editor);
            Mode = SqlEditorMode.Highlighted;
            _banner.IsVisible = false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The native regex library may be missing: keep the editor, without colors.
            DisposeHighlighting();
            Mode = SqlEditorMode.Plain;
            _banner.Text = Strings.EditorNoHighlight;
            _banner.IsVisible = true;
        }
    }

    private void ShowPlainBecauseLarge()
    {
        DisposeHighlighting();
        Mode = SqlEditorMode.Plain;
        _largeDocument = true;
        if (!_longLine)
        {
            _banner.Text = Strings.EditorLargeDocument;
            _banner.IsVisible = true;
        }
    }

    private static int LongestLine(TextDocument document, int offset, int length)
    {
        var start = Math.Clamp(offset, 0, document.TextLength);
        var end = Math.Clamp(offset + length, start, document.TextLength);
        var longest = 0;
        for (var line = document.GetLineByOffset(start); line is not null && line.Offset <= end; line = line.NextLine)
        {
            longest = Math.Max(longest, line.Length);
        }

        return longest;
    }

    private void EnterLongLine(TextEditor editor, TextDocument document)
    {
        _longLine = true;
        editor.IsReadOnly = true;
        editor.WordWrap = true;
        _banner.Text = Strings.Format(Strings.EditorLongLine, LongestLine(document, 0, document.TextLength));
        _banner.IsVisible = true;
        UpdateBreakButton();
    }

    private void UpdateBreakButton() => _breakButton.IsVisible = _longLine && BreakLongLinesCommand is not null;

    // Typing or pasting a line past the limit makes the editor read-only; the line has to shrink well below it
    // (only a programmatic replacement can do that, since the text is no longer editable) to bring editing back.
    private void AdjustLongLine(EditorDocumentChangedEventArgs e)
    {
        if (_editor is null || _document is not AvaloniaEditDocument document)
        {
            return;
        }

        if (!_longLine)
        {
            if (LongestLine(document.Document, e.Offset, e.InsertedLength) > LongLineLimit)
            {
                EnterLongLine(_editor, document.Document);
            }
        }
        else if (LongestLine(document.Document, 0, document.Length) <= LongLineLimit / 5 * 4)
        {
            _longLine = false;
            UpdateBreakButton();
            _editor.IsReadOnly = false;
            _editor.WordWrap = false;
            _banner.IsVisible = _largeDocument;
            if (_largeDocument)
            {
                _banner.Text = Strings.EditorLargeDocument;
            }
        }
    }

    // Typing or pasting across the limit switches the colors off; going well below it brings them back.
    private void AdjustHighlightingToSize()
    {
        if (_editor is null || _document is null)
        {
            return;
        }

        if (!_largeDocument && Mode == SqlEditorMode.Highlighted && _document.Length > HighlightLimit)
        {
            ShowPlainBecauseLarge();
        }
        else if (_largeDocument && _document.Length <= HighlightLimit / 5 * 4)
        {
            _largeDocument = false;
            try
            {
                InstallHighlighting(_editor);
                Mode = SqlEditorMode.Highlighted;
                _banner.IsVisible = false;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                DisposeHighlighting();
                Mode = SqlEditorMode.Plain;
                _banner.Text = Strings.EditorNoHighlight;
            }
        }
    }

    private void InstallHighlighting(TextEditor editor)
    {
        if (FaultInjector?.Invoke(SqlEditorMode.Highlighted) == true)
        {
            throw new DllNotFoundException("Injected highlighting failure.");
        }

        var options = new RegistryOptions(ThemeVariantToTheme());
        var scope = options.GetScopeByLanguageId(options.GetLanguageByExtension(".sql").Id);

        // The tokenizer runs on a worker thread, where a failure to load the native library would escape
        // this try/catch. Tokenize one line here first, which forces the load on the calling thread.
        var registry = new Registry(options);
        registry.LoadGrammar(scope)!.TokenizeLine("SELECT 1");

        _registry = options;
        _installation = editor.InstallTextMate(options);
        _installation.SetGrammar(scope);
    }

    private ThemeName ThemeVariantToTheme() =>
        ActualThemeVariant == ThemeVariant.Dark ? ThemeName.DarkPlus : ThemeName.LightPlus;

    private void ApplyTheme()
    {
        if (_installation is null || _registry is null)
        {
            return;
        }

        var name = ThemeVariantToTheme();
        _installation.SetTheme(_registry.LoadTheme(name));
    }

    private void ShowTextBox(string? banner)
    {
        var box = new TextBox
        {
            AcceptsReturn = true,
            AcceptsTab = true,
            TextWrapping = TextWrapping.NoWrap,
            VerticalContentAlignment = VerticalAlignment.Top,
            FontFamily = EditorFont,
            Text = _document?.GetText() ?? string.Empty,
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(box, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(box, "SQL");
        box.TextChanged += OnBoxTextChanged;
        _box = box;
        Mode = SqlEditorMode.TextBox;
        _surface.Children.Clear();
        _surface.Children.Add(box);
        _hint.Margin = new Thickness(6, 3);
        _surface.Children.Add(_hint);
        _banner.Text = banner;
        _banner.IsVisible = banner is not null;
    }

    private void ReleaseEditor()
    {
        _largeDocument = false;
        DisposeHighlighting();
        if (_search is not null)
        {
            _search.Uninstall();
            _search = null;
        }

        _carets?.Detach();
        if (_editor is not null)
        {
            (_document as AvaloniaEditDocument)?.Detach(_editor.TextArea);
            _editor.Document = new AvaloniaEdit.Document.TextDocument();
            _editor = null;
            _carets = null;
        }

        if (_box is not null)
        {
            _box.TextChanged -= OnBoxTextChanged;
            _box = null;
        }

        _surface.Children.Clear();
    }

    private void DisposeHighlighting()
    {
        _installation?.Dispose();
        _installation = null;
        _registry = null;
    }

    private void OnBoxTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_syncing || _document is null || _box is null)
        {
            return;
        }

        _syncing = true;
        try
        {
            var text = _box.Text ?? string.Empty;
            if (!string.Equals(text, _document.GetText(), StringComparison.Ordinal))
            {
                _document.SetText(text);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void PositionHint(SqlTextEditor editor)
    {
        if (!_hint.IsVisible)
        {
            return; // runs on every layout pass; showing the hint causes a new one
        }

        // The line numbers are drawn in the left margins over the text view, which starts at x = 0.
        var gutter = editor.TextArea.LeftMargins.OfType<Control>().Select(m => m.Bounds.Right).DefaultIfEmpty(0).Max();
        var origin = editor.TextArea.TranslatePoint(default, _surface) ?? default;
        _hint.Margin = new Thickness(origin.X + gutter + 6, origin.Y + 3, 0, 0);
    }

    private void OnDocumentChanged(object? sender, EditorDocumentChangedEventArgs e)
    {
        var empty = _document?.Length == 0;
        if (empty != _wasEmpty)
        {
            _wasEmpty = empty;
            _hint.IsVisible = empty;
        }

        AdjustLongLine(e);
        AdjustHighlightingToSize();

        if (_box is not null && !_syncing && _document is not null)
        {
            _syncing = true;
            try
            {
                _box.Text = _document.GetText();
            }
            finally
            {
                _syncing = false;
            }
        }
    }

    /// <summary>Cuts the selection to the clipboard.</summary>
    public void Cut()
    {
        _editor?.Cut();
        _box?.Cut();
    }

    /// <summary>Copies the selection to the clipboard.</summary>
    public void Copy()
    {
        _editor?.Copy();
        _box?.Copy();
    }

    /// <summary>Pastes the clipboard.</summary>
    public void Paste()
    {
        _editor?.Paste();
        _box?.Paste();
    }

    /// <summary>Selects the whole text.</summary>
    public void SelectAll()
    {
        _editor?.SelectAll();
        _box?.SelectAll();
    }

    /// <summary>The loose cursors of the editor (<c>null</c> in the text box fallback).</summary>
    internal MultiCaret? Carets => _carets;

    /// <summary>Selects the word at the caret, then each next occurrence of it, one more cursor at a time.</summary>
    public void AddNextOccurrence()
    {
        _completionWindow?.Close();
        _carets?.AddNextOccurrence();
    }

    /// <summary>A cursor on every occurrence of the selection or of the word at the caret.</summary>
    public void SelectAllOccurrences()
    {
        _completionWindow?.Close();
        _carets?.SelectAllOccurrences();
    }

    /// <summary>Asks the source for suggestions and shows them under the caret (the TextBox fallback has none).</summary>
    public async Task ShowCompletionAsync()
    {
        if (_editor is not { } editor || CompletionSource is not { } source || _carets is { Count: > 1 })
        {
            return;
        }

        // In a field of a template the selected placeholder goes first, or it would filter the list away.
        if (InSnippet(editor.TextArea) && !editor.TextArea.Selection.IsEmpty)
        {
            editor.TextArea.Selection.ReplaceSelectionWithText(string.Empty);
        }

        try
        {
            if (await source.GetCompletionAsync(CancellationToken.None) is not { Items.Count: > 0 } completion)
            {
                return;
            }

            _completionWindow?.Close();
            var window = new CompletionWindow(editor.TextArea)
            {
                StartOffset = completion.ReplaceStart,
                EndOffset = completion.ReplaceStart + completion.ReplaceLength,
                CloseWhenCaretAtBeginning = false,
            };
            foreach (var item in completion.Items)
            {
                window.CompletionList.CompletionData.Add(new SqlCompletionData(item));
            }

            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(_completionWindow, window))
                {
                    _completionWindow = null;
                }
            };
            _completionWindow = window;
            window.Show();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Completion is a convenience: a failure here must never take the editor or the text with it.
            _completionWindow = null;
        }
    }

    // While the fields of a template are being filled, Tab belongs to them. The handler that does it is internal to the editor.
    private static bool InSnippet(TextArea area) => area.StackedInputHandlers.Any(h => h.GetType().Name == "SnippetInputHandler");

    /// <summary>Expands the template whose abbreviation is before the caret; <c>false</c> when there is none.</summary>
    public bool ExpandSnippet()
    {
        if (_editor is not { IsReadOnly: false } editor || _completionWindow is not null || !editor.TextArea.Selection.IsEmpty
            || _carets is { Count: > 1 } || InSnippet(editor.TextArea) || CompletionSource?.MatchSnippet() is not { } match)
        {
            return false;
        }

        SqlSnippetWriter.Write(editor.TextArea, match.Start, match.Length, match.Snippet);
        return true;
    }

    private void OnSnippetKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None && ExpandSnippet())
        {
            e.Handled = true;
        }
    }

    private sealed class SqlTextEditor : TextEditor
    {
        public SqlTextEditor()
            : base(new SqlTextArea())
        {
        }

        // Derived controls keep the AvaloniaEdit theme only when they ask for the base type's style.
        protected override Type StyleKeyOverride => typeof(TextEditor);
    }
}
