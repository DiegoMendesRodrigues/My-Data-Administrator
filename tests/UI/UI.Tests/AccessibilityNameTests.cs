using System.Xml.Linq;

namespace MyDataAdministrator.UI.Tests;

/// <summary>What a test can reach of accessibility (RNF-MDA-014): a button that shows only an icon still has a name to be read.</summary>
public sealed class AccessibilityNameTests
{
    private static readonly string[] Buttons = ["Button", "ToggleButton", "RepeatButton", "SplitButton"];

    [Fact]
    public void IconOnlyButtons_HaveAnAutomationName()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "MyDataAdministrator.sln")))
        {
            root = root.Parent;
        }

        var controls = Path.Combine(root!.FullName, "src", "Presentation", "Presentation.Controls");
        var nameless = new List<string>();
        var seen = 0;
        foreach (var file in Directory.EnumerateFiles(controls, "*.axaml", SearchOption.AllDirectories))
        {
            foreach (var button in XDocument.Load(file, LoadOptions.SetLineInfo).Descendants().Where(e => Buttons.Contains(e.Name.LocalName)))
            {
                var onlyIcon = button.Attribute("Content") is null
                    && button.Elements().Where(e => !e.Name.LocalName.Contains('.', StringComparison.Ordinal)).ToList() is [{ Name.LocalName: "PathIcon" or "Image" or "Path" }];
                seen += onlyIcon ? 1 : 0;
                if (onlyIcon && !button.Attributes().Any(a => a.Name.LocalName == "AutomationProperties.Name"))
                {
                    nameless.Add($"{Path.GetFileName(file)}:{((System.Xml.IXmlLineInfo)button).LineNumber}");
                }
            }
        }

        Assert.NotEqual(0, seen);
        Assert.Empty(nameless);
    }
}
