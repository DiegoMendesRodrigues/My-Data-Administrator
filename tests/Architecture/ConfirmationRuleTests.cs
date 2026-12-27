using System.Reflection;
using MyDataAdministrator.Application.Abstractions.Security;

namespace MyDataAdministrator.Architecture.Tests;

/// <summary>Nothing that changes a database runs without going through the confirmation tokens (RF-MDA-043, ADR-MDA-020, ADR-MDA-026).</summary>
public sealed class ConfirmationRuleTests
{
    [Theory]
    [InlineData("MyDataAdministrator.Application.Schema.ExecuteSyncUseCase")]
    [InlineData("MyDataAdministrator.Application.Admin.ExecuteAdminActionUseCase")]
    [InlineData("MyDataAdministrator.Application.DataEditing.ApplyDataChangesUseCase")]
    [InlineData("MyDataAdministrator.Application.ItemEditing.ApplyDocumentChangeUseCase")]
    [InlineData("MyDataAdministrator.Application.ItemEditing.ApplyKeyChangeUseCase")]
    [InlineData("MyDataAdministrator.Application.DataImport.ImportDataUseCase")]
    [InlineData("MyDataAdministrator.Application.DataGeneration.GenerateDataUseCase")]
    [InlineData("MyDataAdministrator.Application.DataTransfer.TransferTableUseCase")]
    [InlineData("MyDataAdministrator.Application.DataTransfer.CopyDatabaseUseCase")]
    [InlineData("MyDataAdministrator.Application.DataTransfer.BatchTransferUseCase")]
    [InlineData("MyDataAdministrator.Application.DataComparison.SyncTableDataUseCase")]
    [InlineData("MyDataAdministrator.Application.QueryExecution.ExecuteQueryUseCase")]
    [InlineData("MyDataAdministrator.Application.Monitoring.BackupUseCases")]
    [InlineData("MyDataAdministrator.Application.Monitoring.MonitoringUseCases")]
    [InlineData("MyDataAdministrator.Application.Git.GitCommitUseCase")]
    [InlineData("MyDataAdministrator.Application.Git.GitSyncUseCase")]
    [InlineData("MyDataAdministrator.Application.Git.CloneRepositoryUseCase")]
    public void UseCasesThatChangeADatabaseOrPublish_RequireTheConfirmationTokens(string typeName)
    {
        var type = ProductionAssemblies.ApplicationAssembly.GetType(typeName);

        Assert.NotNull(type);
        var parameters = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).SelectMany(c => c.GetParameters());
        Assert.Contains(parameters, p => p.ParameterType == typeof(IConfirmationTokens));
    }
}
