using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using MyDataAdministrator.Application.Contracts.Backup;
using MyDataAdministrator.Infrastructure.ExternalTools;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>The download of the backup programs (ADR-MDA-061), with a fake server.</summary>
public sealed class ToolPackageInstallerTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("mda-tools-");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public async Task Install_KeepsOnlyProgramsAndLibraries_AndDetectsAChangedFile()
    {
        var zip = Zip(("root/bin/dump.exe", "program"), ("root/bin/a.dll", "library"), ("root/bin/server.exe", "no"), ("root/share/x.txt", "no"));
        using var installer = Installer(zip, zip.Length, Sha(zip));

        var result = await installer.InstallAsync("p", null, Ct);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var bin = Assert.Single(ToolPackageInstaller.Downloaded(_folder.FullName));
        Assert.Equal(["a.dll", "dump.exe"], Directory.GetFiles(bin).Select(Path.GetFileName).Order());
        await File.WriteAllTextAsync(Path.Combine(bin, "dump.exe"), "changed", Ct);
        Assert.Empty(ToolPackageInstaller.Downloaded(_folder.FullName));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task Install_RefusesAnotherFile(int extraBytes, bool rightHash)
    {
        var zip = Zip(("bin/dump.exe", "program"));
        using var installer = Installer(zip, zip.Length + extraBytes, rightHash ? Sha(zip) : new string('0', 64));

        var result = await installer.InstallAsync("p", null, Ct);

        Assert.Equal("tools.integrity_failed", result.Error!.Code);
        Assert.Empty(Directory.GetFileSystemEntries(_folder.FullName));
    }

    [Fact]
    public async Task Install_RefusesAnEntryThatLeavesTheFolder()
    {
        var zip = Zip(("bin/dump.exe", "program"), ("bin/../../evil.dll", "no"));
        using var installer = Installer(zip, zip.Length, Sha(zip));

        var result = await installer.InstallAsync("p", null, Ct);

        Assert.False(File.Exists(Path.Combine(_folder.FullName, "evil.dll")));
        Assert.Empty(Directory.GetFiles(_folder.FullName, "evil.dll", SearchOption.AllDirectories));
        Assert.True(result.IsSuccess || result.Error!.Code == "tools.unpack_failed");
    }

    [Fact]
    public async Task Install_RefusesARedirectToPlainHttp()
    {
        var zip = Zip(("bin/dump.exe", "program"));
        using var installer = Installer(zip, zip.Length, Sha(zip), redirect: "http://vendor.test/p.zip");

        var result = await installer.InstallAsync("p", null, Ct);

        Assert.Equal("tools.download_failed", result.Error!.Code);
    }

    [Fact]
    public void Catalog_UsesHttpsAndOneHashPerPackage()
    {
        Assert.All(ToolCatalog.Windows, p =>
        {
            Assert.Equal(Uri.UriSchemeHttps, p.Url.Scheme);
            Assert.Equal(p.Algorithm == HashAlgorithmName.MD5 ? 32 : 64, p.Info.Sha.Length);
            Assert.True(p.Info.Sha.All(char.IsAsciiHexDigit));
        });
    }

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static byte[] Zip(params (string Path, string Text)[] files)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, text) in files)
            {
                using var writer = new StreamWriter(archive.CreateEntry(path).Open());
                writer.Write(text);
            }
        }

        return stream.ToArray();
    }

    private ToolPackageInstaller Installer(byte[] content, long bytes, string sha, string? redirect = null) => new(
        _folder.FullName,
        [new(new ToolPackageInfo("p", "Product", "1.0", "vendor.test", bytes, "GPL", sha), new("https://vendor.test/p.zip"), HashAlgorithmName.SHA256, ["dump"])],
        new FakeServer(content, redirect));

    private sealed class FakeServer(byte[] content, string? redirect) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (redirect is null)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) });
            }

            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri(redirect);
            return Task.FromResult(response);
        }
    }
}
