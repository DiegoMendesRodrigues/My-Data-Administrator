using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Backup;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Infrastructure.ExternalTools;

/// <summary>One downloadable package: where it is, what it must be and which of its files are kept.</summary>
/// <param name="Info">What the user sees; its <c>Sha</c> is the hash the file must have.</param>
/// <param name="Url">HTTPS address of the vendor.</param>
/// <param name="Algorithm">SHA-256, or MD5 where the vendor publishes nothing better.</param>
/// <param name="Programs">Programs kept, without extension.</param>
internal sealed record ToolPackage(ToolPackageInfo Info, Uri Url, HashAlgorithmName Algorithm, IReadOnlyList<string> Programs);

/// <summary>
/// The catalog is fixed in the code (ADR-MDA-061): a server cannot change an address or a hash, and a new version comes only with
/// a new version of the application.
/// </summary>
internal static class ToolCatalog
{
    public static IReadOnlyList<ToolPackage> Windows { get; } =
    [
        Sha256(
            "mariadb", "MariaDB", "11.8.10", "GPL-2.0", 99_027_722, "05d04b46763ea3dc9111bfc82dc061e0a158c682a73d31ba34b13f2653c88d17",
            "https://archive.mariadb.org/mariadb-11.8.10/winx64-packages/mariadb-11.8.10-winx64.zip", "mariadb-dump", "mariadb"),

        // Oracle publishes only MD5 (and a GPG signature); with the address and the size pinned it still refuses another file.
        new(
            new("mysql", "MySQL", "8.4.13.1", "cdn.mysql.com", 281_355_352, "GPL-2.0", "d05e97a33b1bb0f49d88f09447bc3f9c"),
            new("https://cdn.mysql.com/Downloads/MySQL-8.4/mysql-8.4.13.1-winx64.zip"), HashAlgorithmName.MD5, ["mysqldump", "mysql"]),
        Sha256(
            "postgresql", "PostgreSQL", "19.0", "PostgreSQL License", 68_540_492, "f46b3a4e94a932a3627e0ebc88935a13ed61cee9f6c476b6860635a76eb37e80",
            "https://get.enterprisedb.com/postgresql/postgresql-19.0-4-windows-x64-binaries.zip", "pg_dump", "pg_restore"),
        Sha256(
            "firebird", "Firebird", "5.0.4", "IPL / IDPL", 25_206_603, "01e844fce4d5f53272a76205dbc3a1ba4b782ab8e8eadcd808cdbccd9ce13b72",
            "https://github.com/FirebirdSQL/firebird/releases/download/v5.0.4/Firebird-5.0.4.1812-0-windows-x64.zip", "gbak"),
        Sha256(
            "mongodb", "MongoDB Database Tools", "100.20.1", "Apache-2.0", 45_744_557, "5a1a8aa2c87ca0685ffdcad403601b110d495d44afe579473b8f75ec46621c80",
            "https://fastdl.mongodb.org/tools/db/mongodb-database-tools-windows-x86_64-100.20.1.zip", "mongodump", "mongorestore"),
    ];

    private static ToolPackage Sha256(
        string id, string product, string version, string license, long bytes, string sha, string url, params string[] programs) =>
        new(new(id, product, version, new Uri(url).Host, bytes, license, sha), new(url), HashAlgorithmName.SHA256, programs);
}

/// <summary>Downloads and unpacks the packages of the catalog under the tools folder.</summary>
internal sealed class ToolPackageInstaller(string toolsDirectory, IReadOnlyList<ToolPackage> catalog, HttpMessageHandler handler) : IToolPackageInstaller, IDisposable
{
    private const string Manifest = "tool.sha256";
    private const int MaxRedirects = 5;
    private const long MaxUnpackedBytes = 1_500_000_000;
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(60);

    private readonly HttpClient _client = new(handler) { Timeout = Timeout.InfiniteTimeSpan };

    public ToolPackageInfo? ForTools(IReadOnlyList<string> tools) =>
        tools.Select(tool => catalog.FirstOrDefault(p => p.Programs.Contains(tool))).FirstOrDefault(p => p is not null)?.Info;

    public async Task<Result<Unit>> InstallAsync(string packageId, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        if (catalog.FirstOrDefault(p => p.Info.Id == packageId) is not { } package)
        {
            return Error.Unsupported("tools.no_package", "There is no such package.");
        }

        var work = Path.Combine(toolsDirectory, ".work-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(work);
            var archive = Path.Combine(work, "package.zip");
            var downloaded = await DownloadAsync(package, archive, progress, cancellationToken).ConfigureAwait(false);
            if (downloaded.IsFailure)
            {
                return downloaded;
            }

            var files = Path.Combine(work, "files");
            var unpacked = Unpack(package, archive, files, cancellationToken);
            if (unpacked.IsFailure)
            {
                return unpacked;
            }

            var target = Path.Combine(toolsDirectory, package.Info.Id, package.Info.Version);
            if (Directory.Exists(target))
            {
                Directory.Delete(target, recursive: true);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            Directory.Move(files, target);
            return Unit.Value;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Result<Unit>.Cancelled();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return Failure("tools.download_failed", "The download failed. Check the network and try again.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Failure("tools.unpack_failed", "The package could not be written or unpacked.");
        }
        finally
        {
            try
            {
                if (Directory.Exists(work))
                {
                    Directory.Delete(work, recursive: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A leftover working folder does no harm.
            }
        }
    }

    public void Dispose() => _client.Dispose();

    /// <summary>The folders of downloaded programs whose files still match what was unpacked, newest version first.</summary>
    internal static IEnumerable<string> Downloaded(string toolsDirectory)
    {
        if (!Directory.Exists(toolsDirectory))
        {
            yield break;
        }

        foreach (var package in Directory.GetDirectories(toolsDirectory).Where(d => !Path.GetFileName(d).StartsWith('.')))
        {
            foreach (var version in Directory.GetDirectories(package).OrderByDescending(d => d, StringComparer.Ordinal))
            {
                if (IsIntact(version))
                {
                    var bin = Path.Combine(version, "bin");
                    yield return Directory.Exists(bin) ? bin : version;
                }
            }
        }
    }

    private static bool IsIntact(string folder)
    {
        try
        {
            var lines = File.ReadAllLines(Path.Combine(folder, Manifest));
            return lines.Length > 0 && lines.All(line =>
            {
                var parts = line.Split(' ', 2);
                using var file = File.OpenRead(Path.Combine(folder, parts[1]));
                return Convert.ToHexString(SHA256.HashData(file)).Equals(parts[0], StringComparison.OrdinalIgnoreCase);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or IndexOutOfRangeException)
        {
            return false;
        }
    }

    private static Error Failure(string code, string message) => new(code, message, ErrorCategory.Dependency);

    private async Task<Result<Unit>> DownloadAsync(ToolPackage package, string path, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        using var silence = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        silence.CancelAfter(Silence);
        var address = package.Url;
        for (var redirect = 0; redirect <= MaxRedirects; redirect++)
        {
            if (address.Scheme != Uri.UriSchemeHttps)
            {
                break;
            }

            using var response = await _client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, silence.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect && response.Headers.Location is { } location)
            {
                address = new Uri(address, location);
                continue;
            }

            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is { } length && length != package.Info.Bytes)
            {
                return Mismatch();
            }

            using var hash = IncrementalHash.CreateHash(package.Algorithm);
            await using var source = await response.Content.ReadAsStreamAsync(silence.Token).ConfigureAwait(false);
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            var buffer = new byte[128 * 1024];
            long total = 0;
            long reported = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, silence.Token).ConfigureAwait(false)) > 0)
            {
                silence.CancelAfter(Silence);
                total += read;
                if (total > package.Info.Bytes)
                {
                    return Mismatch();
                }

                hash.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), silence.Token).ConfigureAwait(false);
                if (total - reported >= 1_000_000 || total == package.Info.Bytes)
                {
                    progress?.Report(reported = total);
                }
            }

            return total == package.Info.Bytes && Convert.ToHexString(hash.GetHashAndReset()).Equals(package.Info.Sha, StringComparison.OrdinalIgnoreCase)
                ? Unit.Value
                : Mismatch();
        }

        return Failure("tools.download_failed", "The address of the package redirects somewhere that is not accepted.");

        static Error Mismatch() => Failure("tools.integrity_failed", "The file received is not the one expected; it was thrown away.");
    }

    // Only the programs, the libraries beside them and the client plugins: never the whole archive.
    private static Result<Unit> Unpack(ToolPackage package, string archivePath, string folder, CancellationToken cancellationToken)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        var entries = archive.Entries.Where(e => e.Name.Length > 0).Select(e => (Entry: e, Path: e.FullName.Replace('\\', '/'))).ToList();
        var first = package.Programs[0] + ".exe";
        var found = entries.Where(e => e.Entry.Name.Equals(first, StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.Path.Length).FirstOrDefault();
        if (found.Entry is null)
        {
            return Failure("tools.unpack_failed", "The package does not have the expected program.");
        }

        var directory = found.Path[..^found.Entry.Name.Length];
        var inBin = directory.EndsWith("bin/", StringComparison.OrdinalIgnoreCase);
        var root = inBin ? directory[..^4] : directory;
        var programs = package.Programs.Select(p => p + ".exe").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var binary = inBin ? "bin/" : string.Empty;
        var manifest = new List<string>();
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var full = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        long total = 0;
        foreach (var (entry, path) in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!path.StartsWith(root, StringComparison.Ordinal))
            {
                continue;
            }

            var relative = path[root.Length..];
            var parent = relative[..^entry.Name.Length];
            var library = entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
            var program = parent.Equals(binary, StringComparison.OrdinalIgnoreCase) && programs.Contains(entry.Name);
            var wanted = program
                || (library && (parent.Equals(binary, StringComparison.OrdinalIgnoreCase) || parent is "lib/plugin/" or "plugins/"))
                || relative == "firebird.msg";
            if (!wanted)
            {
                continue;
            }

            var target = Path.GetFullPath(Path.Combine(folder, relative));
            total += entry.Length;
            if (relative.Contains("..", StringComparison.Ordinal) || relative.Contains(':') || !target.StartsWith(full, StringComparison.Ordinal)
                || !kept.Add(target) || total > MaxUnpackedBytes)
            {
                return Failure("tools.unpack_failed", "The package has an entry that is not accepted.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target);
            if (program || library)
            {
                using var file = File.OpenRead(target);
                manifest.Add($"{Convert.ToHexString(SHA256.HashData(file))} {relative}");
            }
        }

        File.WriteAllLines(Path.Combine(folder, Manifest), manifest);
        return Unit.Value;
    }
}
