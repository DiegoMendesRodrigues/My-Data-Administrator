using System.Net.Sockets;
using MyDataAdministrator.Application.Abstractions.Ai;
using MyDataAdministrator.Application.Contracts.Ai;

namespace MyDataAdministrator.Engines.Ai;

internal sealed class LocalAiDetector : ILocalAiDetector
{
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(500);

    public async Task<bool> IsAvailableAsync(string kind, Uri endpoint, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (kind == AiProviderKinds.Ollama && OllamaIsInstalled())
        {
            return true;
        }

        if (!endpoint.IsLoopback)
        {
            return false;
        }

        using var client = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Wait);
        try
        {
            await client.ConnectAsync(endpoint.Host, endpoint.Port, timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    // Looks for the program only: nothing is run.
    private static bool OllamaIsInstalled()
    {
        var name = OperatingSystem.IsWindows() ? "ollama.exe" : "ollama";
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathFullyQualified);
        if (OperatingSystem.IsWindows())
        {
            folders = folders.Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama"));
        }

        return folders.Any(folder => File.Exists(Path.Combine(folder, name)));
    }
}
