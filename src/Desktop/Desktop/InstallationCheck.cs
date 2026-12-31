using System.Runtime.InteropServices;
using MyDataAdministrator.Connectors.Isolation;

namespace MyDataAdministrator.Desktop;

/// <summary>
/// <c>--check-installation</c>: says, without a window, whether a published copy is whole — the helper matches its manifest and the
/// native libraries load. The packages are tested with it on machines without a screen.
/// </summary>
internal static class InstallationCheck
{
    public const string Argument = "--check-installation";

    private static readonly string[] NativeLibraries = ["sqlite3mc", "duckdb", "libSkiaSharp", "libHarfBuzzSharp"];

    public static int Run(string baseDirectory, TextWriter output)
    {
        var problems = new List<string>();
        var host = new HostLaunchOptions(HostLaunchOptions.DefaultHostPath(baseDirectory));
        if (host.VerifyIntegrity() is { } broken)
        {
            problems.Add(broken);
        }

        foreach (var library in NativeLibraries)
        {
            if (!NativeLibrary.TryLoad(library, typeof(InstallationCheck).Assembly, null, out _))
            {
                problems.Add(library + " not loaded");
            }
        }

        output.WriteLine($"My Data Administrator {DesktopHost.ProductVersion()}");
        foreach (var problem in problems)
        {
            output.WriteLine(problem);
        }

        output.WriteLine(problems.Count == 0 ? "installation: complete" : "installation: incomplete");
        return problems.Count == 0 ? 0 : 1;
    }
}
