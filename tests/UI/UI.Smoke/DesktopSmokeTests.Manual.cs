using System.Globalization;
using Avalonia.Controls;
using Avalonia.VisualTree;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Manual;

namespace MyDataAdministrator.UI.Smoke;

public sealed partial class DesktopSmokeTests
{
    [Fact]
    public Task UserManual_ShowsTheContents_AndTheSearchFindsAndWalks() => HeadlessSession.Current.Dispatch(
        async () =>
        {
            var document = ManualParser.Parse(ManualContent.Read("pt-BR"), id => id);
            var manual = new UserManualViewModel(document, CultureInfo.GetCultureInfo("pt-BR"));
            var window = new UserManualWindow
            {
                DataContext = manual,
                ImageFolder = Environment.GetEnvironmentVariable("MDA_MANUAL_IMAGES"),
            };
            window.Show();
            Pump();
            Assert.True(window.GetVisualDescendants().OfType<ListBox>().Single().ItemCount > 20);
            Snapshot(window, "90-manual");

            manual.Query = "conexao";
            await WaitUntilAsync(() => manual.CurrentHit is not null);
            Pump();
            Snapshot(window, "91-manual-search");
            var first = manual.CurrentHit;
            manual.NextCommand.Execute(null);
            Pump();
            Assert.NotEqual(first, manual.CurrentHit);

            // Every chapter draws.
            foreach (var entry in manual.Entries.ToList())
            {
                manual.Open(entry.Id);
                Pump();
            }

            manual.Open("intro");
            var withImage = manual.Entries.First(e => document.Chapters.SelectMany(c => c.Sections)
                .Any(s => s.Id == e.Id && s.Blocks.Any(b => b.Kind == ManualBlockKind.Image)));
            manual.Query = string.Empty;
            manual.Open(withImage.Id);
            Pump();
            Snapshot(window, "92-manual-image");
            window.Close();
        },
        Ct);
}
