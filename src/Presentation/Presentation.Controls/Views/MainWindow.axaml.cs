using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using MyDataAdministrator.Application.Contracts.Appearance;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Main window; its data context is the shell view model.</summary>
public partial class MainWindow : Window
{
    private static readonly TimeSpan StatusInterval = TimeSpan.FromMilliseconds(300);
    private DispatcherTimer? _statusTimer;
    private WindowState _stateBeforeFullScreen = WindowState.Normal;

    /// <summary>Creates the window.</summary>
    public MainWindow()
    {
        InitializeComponent();

        // A click or a key inside a page is what keeps its tab open when another page opens.
        PageContent.AddHandler(PointerPressedEvent, (_, _) => Shell?.MarkPageUsed(), RoutingStrategies.Tunnel, handledEventsToo: true);
        PageContent.AddHandler(KeyDownEvent, (_, _) => Shell?.MarkPageUsed(), RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private ShellViewModel? Shell => DataContext as ShellViewModel;

    /// <inheritdoc />
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        FitToScreen();
        if (Shell is { } shell)
        {
            shell.Appearance.PropertyChanged += OnAppearanceChanged;
            _ = LoadAppearanceAsync(shell);
            _statusTimer = new DispatcherTimer(StatusInterval, DispatcherPriority.Background, (_, _) => Shell?.RefreshEditorStatus());
            _statusTimer.Start();
        }
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _statusTimer?.Stop();
        if (Shell is { } shell)
        {
            shell.Appearance.PropertyChanged -= OnAppearanceChanged;
        }

        base.OnClosed(e);
    }

    private async Task LoadAppearanceAsync(ShellViewModel shell)
    {
        await shell.InitializeAsync();
        ApplyTheme(shell.Appearance.ThemeValue);
    }

    private void OnAppearanceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PreferencesViewModel.ThemeValue) && sender is PreferencesViewModel preferences)
        {
            ApplyTheme(preferences.ThemeValue);
        }
    }

    /// <summary>The theme follows the operating system unless the user picked one.</summary>
    private static void ApplyTheme(string theme)
    {
        if (Avalonia.Application.Current is { } app)
        {
            app.RequestedThemeVariant = theme switch
            {
                AppearanceSettingsDto.ThemeLight => ThemeVariant.Light,
                AppearanceSettingsDto.ThemeDark => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
        }
    }

    /// <inheritdoc />
    protected override void OnKeyDown(Avalonia.Input.KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // The menus only show these gestures; the keys are handled here.
        if (e.Handled || Shell is not { } shell)
        {
            return;
        }

        switch (e.Key, e.KeyModifiers)
        {
            case (Avalonia.Input.Key.F11, Avalonia.Input.KeyModifiers.None):
                ToggleFullScreen();
                break;
            case (Avalonia.Input.Key.Left, Avalonia.Input.KeyModifiers.Alt) when shell.BackCommand.CanExecute(null):
                shell.BackCommand.Execute(null);
                break;
            case (Avalonia.Input.Key.Right, Avalonia.Input.KeyModifiers.Alt) when shell.ForwardCommand.CanExecute(null):
                shell.ForwardCommand.Execute(null);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private async void OnAboutAsync(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (Shell is { } shell)
        {
            await new AboutWindow { DataContext = shell.About }.ShowDialog(this);
        }
    }

    private async void OnShortcutsAsync(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => await new ShortcutsWindow().ShowDialog(this);

    private void OnExit(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close();

    private void OnFullScreen(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => ToggleFullScreen();

    private void ToggleFullScreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _stateBeforeFullScreen;
        }
        else
        {
            _stateBeforeFullScreen = WindowState;
            WindowState = WindowState.FullScreen;
        }
    }

    private void OnUndo(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Edit(editor => editor.Undo(), box => box.Undo());

    private void OnRedo(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Edit(editor => editor.Redo(), box => box.Redo());

    private void OnCut(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Edit(editor => editor.Cut(), box => box.Cut());

    private void OnCopy(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Edit(editor => editor.Copy(), box => box.Copy());

    private void OnPaste(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Edit(editor => editor.Paste(), box => box.Paste());

    private void OnSelectAll(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Edit(editor => editor.SelectAll(), box => box.SelectAll());

    /// <summary>Applies an edit command to the control that has the focus: the SQL editor or a text box.</summary>
    private void Edit(Action<AvaloniaEdit.TextEditor> onEditor, Action<TextBox> onBox)
    {
        var focused = FocusManager?.GetFocusedElement();
        switch (focused)
        {
            case TextBox box:
                onBox(box);
                break;
            case Avalonia.Visual visual when FindEditor(visual) is { } editor:
                onEditor(editor);
                break;
        }
    }

    private static AvaloniaEdit.TextEditor? FindEditor(Avalonia.Visual visual)
    {
        for (var current = visual; current is not null; current = Avalonia.VisualTree.VisualExtensions.GetVisualParent(current))
        {
            if (current is AvaloniaEdit.TextEditor editor)
            {
                return editor;
            }
        }

        return null;
    }

    /// <summary>
    /// At a high display scale (such as 150%) the fixed size can be taller than the usable screen, which
    /// pushes the top and bottom out of view; this shrinks the window to the area and centers it again.
    /// </summary>
    private void FitToScreen()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            return;
        }

        var area = screen.WorkingArea;
        var (width, height) = WindowFit.Fit(Width, Height, area.Width, area.Height, screen.Scaling);
        MinWidth = Math.Min(MinWidth, width);
        MinHeight = Math.Min(MinHeight, height);
        if (width >= Width && height >= Height)
        {
            return;
        }

        Width = width;
        Height = height;
        // A maximized window already fills the area; the size above is the one it restores to.
        if (WindowState != WindowState.Normal)
        {
            return;
        }

        var scaling = screen.Scaling > 0 ? screen.Scaling : 1;
        Position = new PixelPoint(
            area.X + Math.Max(0, (area.Width - (int)(width * scaling)) / 2),
            area.Y + Math.Max(0, (area.Height - (int)(height * scaling)) / 2));
    }
}
