using System.Security.Cryptography;

namespace MyDataAdministrator.Connectors.Isolation;

/// <summary>How to start the helper process of a connector (ADR-MDA-004, ADR-MDA-007).</summary>
/// <param name="HostPath">Full path of the helper executable.</param>
/// <param name="NativeLibraryDirectory">Folder of the native client library the user installed (a path, never a secret); added to the host search path only.</param>
/// <param name="RequireIntegrity">When true the files listed in <c>host.sha256</c> next to the executable must match their hashes before it starts.</param>
/// <param name="IdleTimeout">How long without any frame (heartbeats count) before the host is considered unresponsive and killed.</param>
/// <param name="CancelGrace">How long the host has to obey a cancellation before it is killed.</param>
/// <param name="MaxManagedMemoryMiB">Hard limit of the managed heap of the host (rows stream in batches, so a normal session stays far below it).</param>
public sealed record HostLaunchOptions(
    string HostPath,
    string? NativeLibraryDirectory = null,
    bool RequireIntegrity = true,
    TimeSpan? IdleTimeout = null,
    TimeSpan? CancelGrace = null,
    int MaxManagedMemoryMiB = 1024)
{
    /// <summary>The name of the manifest of hashes written at build time.</summary>
    public const string ManifestName = "host.sha256";

    internal TimeSpan Idle => IdleTimeout ?? TimeSpan.FromSeconds(15);

    internal TimeSpan Grace => CancelGrace ?? TimeSpan.FromSeconds(5);

    /// <summary>The conventional place of the helper: the <c>connector-host</c> folder next to the application.</summary>
    public static string DefaultHostPath(string baseDirectory) =>
        Path.Combine(baseDirectory, "connector-host", OperatingSystem.IsWindows() ? "MyDataAdministrator.ConnectorHost.exe" : "MyDataAdministrator.ConnectorHost");

    /// <summary>Checks the manifest of hashes; returns null when everything matches, otherwise why not.</summary>
    internal string? VerifyIntegrity()
    {
        if (!File.Exists(HostPath))
        {
            return "The connector helper was not found.";
        }

        if (!RequireIntegrity)
        {
            return null;
        }

        var directory = Path.GetDirectoryName(HostPath)!;
        var manifest = Path.Combine(directory, ManifestName);
        if (!File.Exists(manifest))
        {
            return "The integrity manifest of the connector helper is missing.";
        }

        var listed = 0;
        foreach (var line in File.ReadAllLines(manifest))
        {
            var parts = line.Split("  ", 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || parts[1].Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(parts[1]))
            {
                return "The integrity manifest of the connector helper is not valid.";
            }

            var file = Path.Combine(directory, parts[1]);
            if (!File.Exists(file) || !string.Equals(HashOf(file), parts[0], StringComparison.OrdinalIgnoreCase))
            {
                return "A file of the connector helper does not match its recorded hash.";
            }

            listed++;
        }

        return listed == 0 ? "The integrity manifest of the connector helper is empty." : null;
    }

    // Read in blocks: the native libraries have tens of megabytes.
    private static string HashOf(string file)
    {
        using var content = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(content));
    }
}
