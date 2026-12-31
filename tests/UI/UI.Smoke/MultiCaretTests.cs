using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit.Editing;
using MyDataAdministrator.Presentation.Controls.Editor;

namespace MyDataAdministrator.UI.Smoke;

/// <summary>Loose cursors in the SQL editor: what is typed goes to every one of them, and one undo takes it back.</summary>
public sealed class MultiCaretTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Never block on the session: it completes a dispatch on its own thread, where the next test may then start.
    private static Task Run(string text, Action<SqlEditorHost, Window, AvaloniaEditDocument> test) =>
        HeadlessSession.Current.Dispatch(
            () =>
            {
                var document = new AvaloniaEditDocument();
                document.SetText(text);
                document.Document.UndoStack.ClearAll();
                var host = new SqlEditorHost { Document = document };
                var window = new Window { Width = 600, Height = 400, Content = host };
                window.Show();
                Dispatcher.UIThread.RunJobs();
                host.FocusTarget!.Focus();
                try
                {
                    test(host, window, document);
                }
                finally
                {
                    window.Close();
                }
            },
            Ct);

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Type(Window window, string text)
    {
        window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public async Task AnEditorNoLongerShown_IsNotHeldByItsDocument()
    {
        AvaloniaEditDocument? document = null;
        var areas = new List<WeakReference>();
        await HeadlessSession.Current.Dispatch(() => document = ShowAndClose(areas), Ct);
        await HeadlessSession.Current.Dispatch(
            () =>
            {
                Dispatcher.UIThread.RunJobs();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            },
            Ct);

        Assert.Equal(6, areas.Count);
        Assert.InRange(areas.Count(a => a.IsAlive), 0, 1); // The platform may still hold the last one shown.
        GC.KeepAlive(document);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static AvaloniaEditDocument ShowAndClose(List<WeakReference> areas)
        {
            var document = new AvaloniaEditDocument();
            document.SetText("select 1");
            var host = new SqlEditorHost { Document = document };
            var window = new Window { Width = 600, Height = 400 };
            window.Show();
            for (var i = 0; i < 6; i++)
            {
                window.Content = host;
                Dispatcher.UIThread.RunJobs();
                areas.Add(new WeakReference(host.GetVisualDescendants().OfType<TextArea>().Single()));
                window.Content = null;
                Dispatcher.UIThread.RunJobs();
            }

            window.Close();
            return document;
        }
    }

    [Fact]
    public Task PlaceOf_SaysTheLineAndColumn() => Run("a\r\nbcd\n", (_, _, document) =>
    {
        Assert.Equal((1, 1), document.PlaceOf(0));
        Assert.Equal((2, 3), document.PlaceOf(5));
        Assert.Equal((3, 1), document.PlaceOf(7));
    });

    [Fact]
    public Task QuotesAndCommas_OnTwentyLines_UndoneAtOnce() => Run(
        string.Join('\n', Enumerable.Range(1, 20).Select(n => "x" + n)),
        (host, window, document) =>
        {
            var carets = host.Carets!;
            var area = host.GetVisualDescendants().OfType<TextArea>().Single();
            area.Caret.Offset = 0;
            foreach (var line in Enumerable.Range(2, 19).Reverse())
            {
                carets.Add(document.Document.GetLineByNumber(line).Offset);
            }

            Assert.Equal(20, carets.Count);
            Type(window, "'");
            Press(window, PhysicalKey.End);
            Type(window, "',");

            Assert.Equal(string.Join('\n', Enumerable.Range(1, 20).Select(n => $"'x{n}',")), document.GetText());
            Press(window, PhysicalKey.Backspace);
            Assert.StartsWith("'x1'\n'x2'\n", document.GetText(), StringComparison.Ordinal);

            document.Document.UndoStack.Undo(); // the backspace
            document.Document.UndoStack.Undo(); // ',
            document.Document.UndoStack.Undo(); // '
            Assert.StartsWith("x1\nx2\n", document.GetText(), StringComparison.Ordinal);
            Assert.Equal(1, carets.Count);
        });

    // Column selection is the editor's own (stage 1): a zero-width column over several lines takes what is typed.
    [Fact]
    public Task ColumnSelection_WritesOnEveryLine_AndUndoesAtOnce() => Run(
        "aa\nbb\ncc",
        (host, window, document) =>
        {
            host.GetVisualDescendants().OfType<TextArea>().Single().Caret.Offset = 0;
            Press(window, PhysicalKey.ArrowDown, RawInputModifiers.Alt | RawInputModifiers.Shift);
            Press(window, PhysicalKey.ArrowDown, RawInputModifiers.Alt | RawInputModifiers.Shift);

            Type(window, "'");

            Assert.Equal("'aa\n'bb\n'cc", document.GetText());
            document.Document.UndoStack.Undo();
            Assert.Equal("aa\nbb\ncc", document.GetText());
        });

    [Fact]
    public Task NextOccurrence_ThenTyping_RenamesEveryOne() => Run(
        "select Nome, nome from t where nome = 'a'",
        (host, window, document) =>
        {
            var area = host.GetVisualDescendants().OfType<TextArea>().Single();
            area.Caret.Offset = 9;

            host.AddNextOccurrence(); // the word
            Assert.Equal(1, host.Carets!.Count);
            host.AddNextOccurrence();
            host.AddNextOccurrence();
            Assert.Equal(3, host.Carets.Count);
            host.AddNextOccurrence(); // there is no fourth
            Assert.Equal(3, host.Carets.Count);

            Type(window, "id");
            Assert.Equal("select id, id from t where id = 'a'", document.GetText());

            Press(window, PhysicalKey.Escape);
            Assert.Equal(1, host.Carets.Count);
        });

    [Fact]
    public Task AllOccurrences_DeleteAndSelectWithShift() => Run(
        "a1 a2 a3",
        (host, window, document) =>
        {
            var area = host.GetVisualDescendants().OfType<TextArea>().Single();
            area.Selection = Selection.Create(area, 0, 1);
            area.Caret.Offset = 1;

            host.SelectAllOccurrences();
            Assert.Equal(3, host.Carets!.Count);
            Press(window, PhysicalKey.Delete);
            Assert.Equal("1 2 3", document.GetText());

            Press(window, PhysicalKey.ArrowRight, RawInputModifiers.Shift);
            Assert.All(host.Carets.Cursors, c => Assert.Equal(1, c.Length));
            Type(window, "b");
            Assert.Equal("b b b", document.GetText());
        });

    [Fact]
    public Task AnythingElse_GoesBackToOneCursor() => Run(
        "ab ab",
        (host, window, document) =>
        {
            host.GetVisualDescendants().OfType<TextArea>().Single().Caret.Offset = 0;
            host.SelectAllOccurrences();
            Assert.Equal(2, host.Carets!.Count);

            document.Replace(0, 0, "x "); // something else changes the text

            Assert.Equal(1, host.Carets.Count);
        });
}
