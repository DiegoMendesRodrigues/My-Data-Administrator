using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>Projects (ADR-MDA-085 and ADR-MDA-087) on the real host and the real disk.</summary>
public sealed partial class DesktopCompositionTests
{
    private string ProjectPath => Path.Combine(_directory, "project");

    private Task<T> Project<T>(Func<IProjectUseCases, Task<T>> action) => RunAsync(action);

    private Task<T> ProjectFiles<T>(Func<IProjectFileUseCases, Task<T>> action) => RunAsync(action);

    private async Task<ProjectDto> CreateProjectAsync()
    {
        var created = await Project(u => u.CreateAsync("Vendas", ProjectPath, Ct));
        Assert.True(created.IsSuccess, created.Error?.Message);
        return created.Value;
    }

    [Fact]
    public async Task Project_NeverWritesWhatTellsAboutTheServer()
    {
        // The password of this connection must not depend on the vault of the machine: a CI runner has none.
        await UseMemorySecretsAsync();
        var profile = (await RunAsync<ICreateConnectionUseCase, Result<ConnectionProfileDto>>(u => u.ExecuteAsync(
            new CreateConnectionRequest(
                "Producao secreta", "postgresql", "Production", "UsernamePassword", "db.interno.example:5432", "folha_pagamento",
                "usuario_admin", "s3nh4-secreta", false, true, 15), Ct))).Value;
        var project = await CreateProjectAsync();
        var connection = new Domain.Common.ConnectionId(profile.Id);

        var alias = await Project(u => u.AddConnectionAsync(project.Id, connection, Ct));
        Assert.True(alias.IsSuccess, alias.Error?.Message);
        Assert.True((await ProjectFiles(u => u.CreateFileAsync(project.Id, "Scripts/clientes.sql", Ct))).IsSuccess);
        Assert.True((await Project(u => u.SetScriptConnectionAsync(project.Id, "Scripts/clientes.sql", alias.Value, Ct))).IsSuccess);

        var everything = string.Concat(Directory.EnumerateFiles(ProjectPath, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        foreach (var secret in new[] { "db.interno.example", "folha_pagamento", "usuario_admin", "s3nh4-secreta", "Producao", profile.Id.ToString("D") })
        {
            Assert.DoesNotContain(secret, everything, StringComparison.OrdinalIgnoreCase);
        }

        var details = (await Project(u => u.LoadAsync(project.Id, Ct))).Value;
        Assert.Equal(connection, details.Links[alias.Value]);
        Assert.Equal(alias.Value, Assert.Single(details.Manifest.Scripts).Connection);

        // A rename of the folder takes the tie with it; a delete removes it.
        Assert.True((await ProjectFiles(u => u.RenameAsync(project.Id, "Scripts", "Consultas", Ct))).IsSuccess);
        details = (await Project(u => u.LoadAsync(project.Id, Ct))).Value;
        Assert.Equal("Consultas/clientes.sql", Assert.Single(details.Manifest.Scripts).Path);
        Assert.True((await ProjectFiles(u => u.DeleteAsync(project.Id, "Consultas/clientes.sql", Ct))).IsSuccess);
        Assert.Empty((await Project(u => u.LoadAsync(project.Id, Ct))).Value.Manifest.Scripts);
    }

    [Theory]
    [InlineData("../fora.sql")]
    [InlineData("Scripts/../../fora.sql")]
    [InlineData("/etc/passwd")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData(".git/config")]
    [InlineData(".GIT/config")]
    [InlineData("GIT~1/config")]
    [InlineData("Scripts/con.sql")]
    [InlineData("Scripts/a.sql:fluxo")]
    [InlineData("Scripts/termina.")]
    [InlineData("Scripts/nome\u202Eqls.exe")]
    public async Task Project_RefusesHostilePaths(string path)
    {
        var project = await CreateProjectAsync();

        var resolved = await ProjectFiles(u => u.ResolveAsync(project.Id, path, Ct));
        var created = await ProjectFiles(u => u.CreateFileAsync(project.Id, path, Ct));
        var deleted = await ProjectFiles(u => u.DeleteAsync(project.Id, path, Ct));

        Assert.True(resolved.IsFailure);
        Assert.True(created.IsFailure);
        Assert.True(deleted.IsFailure);
    }

    [Fact]
    public async Task Project_DoesNotFollowLinks()
    {
        var project = await CreateProjectAsync();
        var outside = Path.Combine(_directory, "outside");
        Directory.CreateDirectory(outside);
        await File.WriteAllTextAsync(Path.Combine(outside, "secret.txt"), "segredo", Ct);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(ProjectPath, "atalho"), outside);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("Symbolic links need a privilege on this system.");
        }

        var tree = (await ProjectFiles(u => u.ListAsync(project.Id, Ct))).Value;
        Assert.True(tree.Entries.Single(e => e.Path == "atalho").IsLink);
        Assert.DoesNotContain(tree.Entries, e => e.Path.StartsWith("atalho/", StringComparison.Ordinal));
        Assert.True((await ProjectFiles(u => u.ResolveAsync(project.Id, "atalho/secret.txt", Ct))).IsFailure);
        Assert.True((await ProjectFiles(u => u.DeleteAsync(project.Id, "atalho", Ct))).IsSuccess);
        Assert.True(File.Exists(Path.Combine(outside, "secret.txt")));
    }

    [Fact]
    public async Task Project_FolderRulesAndProjectFile()
    {
        Assert.True((await Project(u => u.CreateAsync("Tudo", _directory, Ct))).IsFailure); // Holds the data folder.
        Assert.True((await Project(u => u.CreateAsync("Dados", Path.Combine(_directory, "data", "p"), Ct))).IsFailure);
        Assert.True((await Project(u => u.CreateAsync("Casa", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Ct))).IsFailure);

        var project = await CreateProjectAsync();
        var manifest = Path.Combine(ProjectPath, "mda-project.json");
        var first = await File.ReadAllTextAsync(manifest, Ct);
        Assert.DoesNotContain('\r', first);
        Assert.True(File.Exists(Path.Combine(ProjectPath, ".gitignore")));
        Assert.Equal("project.already_exists", (await Project(u => u.CreateAsync("Outra", ProjectPath, Ct))).Error!.Code);

        // Opening the same folder again is the same project.
        Assert.Equal(project.Id, (await Project(u => u.OpenFolderAsync(ProjectPath, false, Ct))).Value.Id);

        // A newer format and a file in conflict are shown, never rewritten.
        foreach (var content in new[] { first.Replace("\"formatVersion\": 1", "\"formatVersion\": 9", StringComparison.Ordinal), "<<<<<<< HEAD\n" + first })
        {
            await File.WriteAllTextAsync(manifest, content, Ct);
            var details = (await Project(u => u.LoadAsync(project.Id, Ct))).Value;
            Assert.True(details.ReadOnly);
            Assert.True((await Project(u => u.RemoveConnectionAsync(project.Id, "x", Ct))).IsFailure);
            Assert.Equal(content, await File.ReadAllTextAsync(manifest, Ct));
        }

        Assert.True((await Project(u => u.ForgetAsync(project.Id, Ct))).IsSuccess);
        Assert.True(File.Exists(manifest));
    }
}
