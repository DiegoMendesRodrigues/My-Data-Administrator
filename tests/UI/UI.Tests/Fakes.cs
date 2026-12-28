using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Editor;
using MyDataAdministrator.Application.Contracts.History;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.ViewModels.Editor;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.UI.Tests;

/// <summary>Resolves every use case to the same <see cref="FakeBackend"/>.</summary>
internal sealed class FakeRunner(FakeBackend backend) : IUseCaseRunner
{
    public Task<TResult> RunAsync<TUseCase, TResult>(Func<TUseCase, Task<TResult>> action)
        where TUseCase : notnull => action((TUseCase)(object)backend);
}

/// <summary>In-memory <see cref="IEditorDocument"/>: the view models never see the editor component.</summary>
internal sealed class FakeEditorDocument : IEditorDocument
{
    private string _text = string.Empty;

    public event EventHandler<EditorDocumentChangedEventArgs>? Changed;

    public int Length => _text.Length;

    public int Version { get; private set; }

    public int CaretOffset { get; set; }

    public EditorSelection Selection { get; set; }

    public int ChangeCount { get; private set; }

    public string GetText() => _text;

    public int RangeReads { get; private set; }

    public string GetText(int offset, int length)
    {
        RangeReads++;
        return _text.Substring(offset, length);
    }

    public void Replace(int offset, int length, string text)
    {
        _text = _text.Remove(offset, length).Insert(offset, text);
        Version++;
        ChangeCount++;
        Changed?.Invoke(this, new EditorDocumentChangedEventArgs(offset, text.Length));
    }

    public void SetText(string text) => Replace(0, _text.Length, text);
}

internal sealed class FakeEditorDocumentFactory : IEditorDocumentFactory
{
    public IEditorDocument Create() => new FakeEditorDocument();
}

/// <summary>Splits on <c>;</c> only: enough to test which statement the caret picks.</summary>
internal sealed class FakeStatementSplitter : IStatementSplitter
{
    public SqlSplitResult Split(string dialectId, string sql)
    {
        var spans = new List<SqlStatementSpan>();
        var start = 0;
        while (start < sql.Length)
        {
            var end = sql.IndexOf(';', start);
            end = end < 0 ? sql.Length : end;
            var text = sql.AsSpan(start, end - start);
            var trimmed = text.TrimStart();
            if (!trimmed.IsEmpty)
            {
                var offset = start + (text.Length - trimmed.Length);
                spans.Add(new SqlStatementSpan(offset, end - offset, Math.Min(end + 1, sql.Length)));
            }

            start = end + 1;
        }

        return new SqlSplitResult(spans, true);
    }
}

internal sealed class FakeDialectRegistry : ISqlDialectRegistry
{
    private static readonly SqlDialectInfo Ansi = new(SqlDialectIds.Ansi, "ANSI SQL");

    public IReadOnlyList<SqlDialectInfo> Dialects => [Ansi];

    public SqlDialectInfo Resolve(string connectorId) => Ansi;

    public bool IsMapped(string connectorId) => true;
}

/// <summary>Treats the word before the caret as the prefix and a trailing dot as a qualifier; records the known objects it gets.</summary>
internal sealed class FakeCompletionService : ISqlCompletionService
{
    public IReadOnlyCollection<SqlKnownObject> LastKnown { get; private set; } = [];

    public SqlCompletionContext Analyze(string dialectId, string text, int caret)
    {
        var start = caret;
        while (start > 0 && char.IsLetterOrDigit(text[start - 1]))
        {
            start--;
        }

        string? qualifier = null;
        if (start > 0 && text[start - 1] == '.')
        {
            var q = start - 1;
            var from = q;
            while (from > 0 && char.IsLetterOrDigit(text[from - 1]))
            {
                from--;
            }

            qualifier = text[from..q];
        }

        return new SqlCompletionContext(!text.Contains('\''), start, caret - start, qualifier, false);
    }

    public IReadOnlyList<SqlCompletionItem> Complete(
        string dialectId, string text, SqlCompletionContext context, IReadOnlyCollection<SqlKnownObject> known, int limit = 200)
    {
        LastKnown = known;
        return [.. known
            .Where(k => context.Qualifier is null || string.Equals(k.Qualifier, context.Qualifier, StringComparison.OrdinalIgnoreCase))
            .Select(k => new SqlCompletionItem(k.Name, k.Name, k.Kind, k.Detail))];
    }
}

/// <summary>One box per table, in a row; the diagram renderers return fixed text.</summary>
internal sealed class FakeDiagrams : MyDataAdministrator.Application.Abstractions.Schema.IErDiagramService
{
    public MyDataAdministrator.Application.Abstractions.Schema.ErDiagramModel Layout(MyDataAdministrator.Application.Contracts.Schema.SchemaSnapshot snapshot) =>
        new([.. snapshot.Tables.Select((t, i) => new MyDataAdministrator.Application.Abstractions.Schema.ErBox(KeyOf(t), KeyOf(t), [], i * 100, 0, 80, 40))], [], 100 * snapshot.Tables.Count + 20, 100);

    public string ToSvg(MyDataAdministrator.Application.Abstractions.Schema.ErDiagramModel diagram) => "<svg/>";

    public byte[] ToPdf(MyDataAdministrator.Application.Abstractions.Schema.ErDiagramModel diagram) => [37, 80, 68, 70];

    private static string KeyOf(MyDataAdministrator.Application.Contracts.Schema.SchemaTable table) => table.Schema is null ? table.Name : table.Schema + "." + table.Name;
}

/// <summary>PNG renderer that returns the PNG signature.</summary>
internal sealed class FakeImages : MyDataAdministrator.Presentation.ViewModels.Files.IDiagramImageRenderer
{
    public byte[] RenderPng(MyDataAdministrator.Application.Abstractions.Schema.ErDiagramModel diagram) => [0x89, 0x50, 0x4E, 0x47];
}

/// <summary>Text form of a snapshot for the model page tests: the dialect and the table names.</summary>
internal sealed class FakeModelSerializer : ISchemaModelSerializer
{
    public string Serialize(SchemaSnapshot snapshot) => snapshot.Dialect + "|" + string.Join(",", snapshot.Tables.Select(t => t.Name));

    public Result<SchemaSnapshot> Deserialize(string text)
    {
        var parts = text.Split('|');
        return parts.Length != 2
            ? Error.Validation("model.invalid", "The file is not a valid model file.")
            : new SchemaSnapshot(parts[0], null, "from-file", [.. parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(n => new SchemaTable(null, n, [], null, [], [], [], []))], []);
    }
}

/// <summary>In-memory model files, with the paths the next dialogs will return.</summary>
internal sealed class FakeModelFileService : IModelFileService
{
    public Dictionary<string, string> Files { get; } = [];

    public string? NextOpenPath { get; set; }

    public string? NextSavePath { get; set; }

    public Task<string?> PickOpenPathAsync(CancellationToken cancellationToken) => Task.FromResult(NextOpenPath);

    public Task<string?> PickSavePathAsync(string suggestedName, CancellationToken cancellationToken) => Task.FromResult(NextSavePath);

    public Dictionary<string, byte[]> Binary { get; } = [];

    public string? NextDiagramPath { get; set; }

    public Task<string?> PickDiagramSavePathAsync(string suggestedName, string extension, CancellationToken cancellationToken) => Task.FromResult(NextDiagramPath);

    public Task<Result<Unit>> WriteBytesAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        Binary[path] = content;
        return Task.FromResult(Result.Success());
    }

    public Task<Result<string>> ReadAsync(string path, CancellationToken cancellationToken) =>
        Task.FromResult(Files.TryGetValue(path, out var text) ? Result<string>.Success(text) : Error.NotFound("model.file_unreadable", "Missing."));

    public Task<Result<Unit>> WriteAsync(string path, string text, CancellationToken cancellationToken)
    {
        Files[path] = text;
        return Task.FromResult(Result.Success());
    }
}

/// <summary>In-memory script files, with the paths the next dialogs will return.</summary>
internal sealed class FakeScriptFileService : IScriptFileService
{
    public Task<string?> PickReportFileAsync(string suggestedName, string extension, CancellationToken cancellationToken) => Task.FromResult(NextReportPath);

    public string? NextReportPath { get; set; }

    public string? NextOpenPath { get; set; }

    public string? NextSavePath { get; set; }

    public Dictionary<string, ScriptFileContent> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<(string Path, string Text, ScriptEncoding Encoding)> Written { get; } = [];

    public Error? WriteError { get; set; }

    public Task<string?> PickOpenPathAsync(CancellationToken cancellationToken) => Task.FromResult(NextOpenPath);

    public Task<string?> PickSavePathAsync(string suggestedName, CancellationToken cancellationToken) => Task.FromResult(NextSavePath);

    public string? NextImportFile { get; set; }

    public Task<string?> PickImportFileAsync(CancellationToken cancellationToken) => Task.FromResult(NextImportFile);

    public ExportFileChoice? NextExportFile { get; set; }

    public Task<ExportFileChoice?> PickExportFileAsync(string suggestedName, CancellationToken cancellationToken) => Task.FromResult(NextExportFile);

    public Task<Result<ScriptFileContent>> ReadAsync(string path, CancellationToken cancellationToken) =>
        Task.FromResult(Files.TryGetValue(Path.GetFullPath(path), out var file)
            ? Result<ScriptFileContent>.Success(file)
            : Result<ScriptFileContent>.Failure(new Error("script.read_failed", "missing", ErrorCategory.LocalStorage)));

    public Task<Result<Unit>> WriteAsync(string path, string text, ScriptEncoding encoding, CancellationToken cancellationToken)
    {
        if (WriteError is { } error)
        {
            return Task.FromResult(Result.Failure(error));
        }

        Written.Add((Path.GetFullPath(path), text, encoding));
        return Task.FromResult(Result.Success());
    }
}

internal sealed class FakeFileDialog : IFileDialogService
{
    public string? NextPath { get; set; }

    public Task<string?> PickDatabaseFileAsync() => Task.FromResult(NextPath);

    public Task<string?> PickCertificateFileAsync() => Task.FromResult(NextPath);

    public string? NextFolder { get; set; }

    public Task<string?> PickFolderAsync() => Task.FromResult(NextFolder);
}

internal sealed class FakeDataLocation : IDataLocationService
{
    public string ConfiguredFolder { get; set; } = "/data/mda";

    public bool IsOverridden { get; set; }

    public string? Requested { get; private set; }

    public DataFolderResult Result { get; set; } = new(DataFolderProblem.None);

    public DataFolderResult Change(string folder)
    {
        Requested = folder;
        if (Result.Problem == DataFolderProblem.None)
        {
            ConfiguredFolder = folder;
        }

        return Result;
    }
}

/// <summary>Scriptable implementation of every use case the view models call.</summary>
internal sealed partial class FakeBackend :
    MyDataAdministrator.Application.Abstractions.UseCases.ISessionTransactionUseCases, IListConnectionsUseCase, ICatalogUseCases, IAccessControlUseCases, IUpdateConnectionPasswordUseCase, IListConnectorsUseCase, ICreateConnectionUseCase, ITestConnectionUseCase,
    IOpenSessionUseCase, ICloseSessionUseCase, IExecuteQueryUseCase, IListMetadataUseCase,
    IUpdateConnectionUseCase, MyDataAdministrator.Application.Abstractions.UseCases.ISetConnectionGroupUseCase, MyDataAdministrator.Application.Abstractions.UseCases.IRenameConnectionUseCase, IDuplicateConnectionUseCase, IDeleteConnectionUseCase, IGetCreateScriptUseCase,
    IQueryHistoryUseCases, IEditorDraftUseCases, IBrowseTableDataUseCase, IExportDataUseCase, MyDataAdministrator.Application.Abstractions.UseCases.IApplyDataChangesUseCase,
    MyDataAdministrator.Application.Abstractions.UseCases.IPreviewImportUseCase, MyDataAdministrator.Application.Abstractions.UseCases.IImportDataUseCase, MyDataAdministrator.Application.Abstractions.UseCases.IExportImportReportUseCase,
    MyDataAdministrator.Application.Abstractions.UseCases.IPreviewAdminActionUseCase, MyDataAdministrator.Application.Abstractions.UseCases.IExecuteAdminActionUseCase,
    MyDataAdministrator.Application.Abstractions.UseCases.IAppearanceUseCases, MyDataAdministrator.Application.Abstractions.UseCases.IShortcutUseCases, MyDataAdministrator.Application.Abstractions.UseCases.IMonitoringUseCases, MyDataAdministrator.Application.Abstractions.UseCases.IMetricsUseCases, MyDataAdministrator.Application.Abstractions.UseCases.IQueryAnalysisUseCases, MyDataAdministrator.Application.Abstractions.UseCases.IAlertUseCases, MyDataAdministrator.Application.Abstractions.UseCases.IBackupUseCases, MyDataAdministrator.Application.Abstractions.UseCases.IAiProviderUseCases, MyDataAdministrator.Application.Abstractions.UseCases.IAiAssistantUseCases, MyDataAdministrator.Application.Abstractions.UseCases.IAuditUseCases, IReadSchemaUseCase, IGenerateSchemaScriptUseCase, MyDataAdministrator.Application.Abstractions.UseCases.ICompareSchemaUseCase,
    MyDataAdministrator.Application.Abstractions.UseCases.IPreviewSyncUseCase, MyDataAdministrator.Application.Abstractions.UseCases.IExecuteSyncUseCase, MyDataAdministrator.Application.Abstractions.UseCases.IMigrationHistoryUseCases,
    MyDataAdministrator.Application.Abstractions.UseCases.IListTablesUseCase, MyDataAdministrator.Application.Abstractions.UseCases.ITransferTableUseCase, ICopyDatabaseUseCase,
    MyDataAdministrator.Application.Abstractions.UseCases.ITransferLeftoverUseCases,
    MyDataAdministrator.Application.Abstractions.UseCases.ISshHostKeyUseCases
{
    public Task<MyDataAdministrator.BuildingBlocks.Result<SshHostKeyDto>> ProbeAsync(
        NetworkRouteDto route, string? proxyPassword, Guid? connectionId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.BuildingBlocks.Unit>> TrustAsync(
        SshHostKeyDto key, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<MyDataAdministrator.BuildingBlocks.Result<IReadOnlyList<SshKnownHostDto>>> MyDataAdministrator.Application.Abstractions.UseCases.ISshHostKeyUseCases.ListAsync(
        CancellationToken cancellationToken) =>
        Task.FromResult<MyDataAdministrator.BuildingBlocks.Result<IReadOnlyList<SshKnownHostDto>>>(Array.Empty<SshKnownHostDto>());

    public Task<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.BuildingBlocks.Unit>> RemoveAsync(
        string host, int port, CancellationToken cancellationToken) => throw new NotSupportedException();

    public MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Abstractions.UseCases.SessionTransactionDto> Get(Guid sessionId) =>
        new MyDataAdministrator.Application.Abstractions.UseCases.SessionTransactionDto(false, false, null, null, 0);

    public MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Abstractions.UseCases.SessionTransactionDto> SetManual(
        Guid sessionId, bool manual, string? isolationLevel) => Get(sessionId);

    Task<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Abstractions.UseCases.SessionTransactionDto>>
        MyDataAdministrator.Application.Abstractions.UseCases.ISessionTransactionUseCases.CommitAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(Get(sessionId));

    Task<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.Application.Abstractions.UseCases.SessionTransactionDto>>
        MyDataAdministrator.Application.Abstractions.UseCases.ISessionTransactionUseCases.RollbackAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(Get(sessionId));

    /// <summary>The tables the copy of a database finds.</summary>
    public IReadOnlyList<MyDataAdministrator.Application.Contracts.Transfer.CopyTableSummary> CopyTables { get; set; } = [new("records", 13, 0, 0, false)];

    /// <summary>When set, what the copy answers instead of copying (the call that carries the token).</summary>
    public Func<Result<MyDataAdministrator.Application.Contracts.Transfer.CopyDatabaseReportDto>>? CopyOutcome { get; set; }

    /// <summary>When set, what the analysis answers (the call without the token).</summary>
    public Func<Result<MyDataAdministrator.Application.Contracts.Transfer.CopyDatabaseReportDto>>? CopyAnalysis { get; set; }

    /// <summary>Every request of a copy, the analysis and the copy itself.</summary>
    public List<MyDataAdministrator.Application.Contracts.Transfer.CopyDatabaseRequest> CopyRequests { get; } = [];

    Task<Result<MyDataAdministrator.Application.Contracts.Transfer.CopyDatabaseReportDto>> ICopyDatabaseUseCase.ExecuteAsync(MyDataAdministrator.Application.Contracts.Transfer.CopyDatabaseRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        CopyRequests.Add(request);
        var rows = CopyTables.Where(t => !t.Skipped).Sum(t => t.SourceRows);
        if (request.ConfirmationToken is null)
        {
            return Task.FromResult(CopyAnalysis?.Invoke() ?? new MyDataAdministrator.Application.Contracts.Transfer.CopyDatabaseReportDto(
                false, CopyTables.Count, rows, 0, 0, "query.confirmation_required", "confirm", null,
                new("copy-token", "db", "Write", false, false, DateTimeOffset.UnixEpoch))
            { Details = CopyTables });
        }

        if (OnCopy?.Invoke() is { } running)
        {
            return running;
        }

        return Task.FromResult(CopyOutcome?.Invoke() ?? new MyDataAdministrator.Application.Contracts.Transfer.CopyDatabaseReportDto(
            true, CopyTables.Count, rows, rows, 0, null, null, null, null)
        { Details = [.. CopyTables.Select(t => t with { RowsCopied = t.Skipped ? 0 : t.SourceRows })] });
    }

    /// <summary>What the preview returns.</summary>
    public Result<SyncPreviewDto> PreviewResult { get; set; } = new SyncPreviewDto(
        new SchemaPlan([], new SchemaScript([new("DROP TABLE t", "t", true)], [])), true, false, true, null,
        new MyDataAdministrator.Application.Contracts.Queries.ConfirmationRequestDto("tok", "db", "SchemaChange", true, false, DateTimeOffset.UnixEpoch));

    /// <summary>What the run returns.</summary>
    public Result<SyncResultDto> SyncResult { get; set; } = new SyncResultDto(SyncStatus.Applied, 1, 1, null, null, null, null);

    /// <summary>The requests of the last preview and run.</summary>
    public SyncRequest? LastPreview { get; private set; }

    /// <summary>The request of the last run.</summary>
    public SyncRequest? LastSync { get; private set; }

    /// <summary>How many times a run was asked for.</summary>
    public int Syncs { get; private set; }

    /// <summary>Replaces <see cref="SyncResult"/> when something has to happen during the run.</summary>
    public Func<Task<Result<SyncResultDto>>>? OnSync { get; set; }

    /// <summary>Replaces the other results of a copy when something has to happen during it.</summary>
    public Func<Task<Result<MyDataAdministrator.Application.Contracts.Transfer.CopyDatabaseReportDto>>?>? OnCopy { get; set; }

    /// <summary>Runs shown in the history.</summary>
    public List<MigrationRunDto> MigrationRuns { get; } = [];

    Task<Result<SyncPreviewDto>> MyDataAdministrator.Application.Abstractions.UseCases.IPreviewSyncUseCase.ExecuteAsync(SyncRequest request, CancellationToken cancellationToken)
    {
        LastPreview = request;
        return Task.FromResult(PreviewResult);
    }

    Task<Result<SyncResultDto>> MyDataAdministrator.Application.Abstractions.UseCases.IExecuteSyncUseCase.ExecuteAsync(SyncRequest request, CancellationToken cancellationToken)
    {
        LastSync = request;
        Syncs++;
        return OnSync?.Invoke() ?? Task.FromResult(SyncResult);
    }

    Task<Result<IReadOnlyList<MigrationRunDto>>> MyDataAdministrator.Application.Abstractions.UseCases.IMigrationHistoryUseCases.ListAsync(Guid? connectionId, int take, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<MigrationRunDto>>.Success(MigrationRuns.ToArray()));

    Task<Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Transfer.TableRefDto>>> MyDataAdministrator.Application.Abstractions.UseCases.IListTablesUseCase.ExecuteAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Transfer.TableRefDto>>.Success([new("table/t", null, "t-" + sessionId)]));

    /// <summary>What a table transfer does; by default it is refused.</summary>
    public Func<CancellationToken, Task<Result<MyDataAdministrator.Application.Contracts.Transfer.TransferReportDto>>>? OnTransfer { get; set; }

    /// <summary>Units the transfer page reports as possibly incomplete.</summary>
    public List<MyDataAdministrator.Application.Contracts.Transfer.TransferLeftoverDto> Leftovers { get; } = [];

    Task<Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Transfer.TransferLeftoverDto>>> MyDataAdministrator.Application.Abstractions.UseCases.ITransferLeftoverUseCases.ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Transfer.TransferLeftoverDto>>.Success([.. Leftovers]));

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.ITransferLeftoverUseCases.DismissAsync(Guid id, CancellationToken cancellationToken)
    {
        Leftovers.RemoveAll(l => l.Id == id);
        return Task.FromResult(Result.Success());
    }

    Task<Result<MyDataAdministrator.Application.Contracts.Transfer.TransferReportDto>> MyDataAdministrator.Application.Abstractions.UseCases.ITransferTableUseCase.ExecuteAsync(MyDataAdministrator.Application.Contracts.Transfer.TransferRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken) =>
        OnTransfer?.Invoke(cancellationToken) ?? Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Transfer.TransferReportDto>.Failure(Error.Unsupported("fake", "fake")));

    Task<Result<int>> MyDataAdministrator.Application.Abstractions.UseCases.IMigrationHistoryUseCases.PurgeAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<int>.Success(0));

    /// <summary>What the comparison returns.</summary>
    public Result<SchemaPlan> CompareResult { get; set; } = new SchemaPlan([], new SchemaScript([], []));

    /// <summary>The structures of the last comparison.</summary>
    public (SchemaSnapshot Desired, SchemaSnapshot Current)? LastCompare { get; private set; }

    Result<SchemaPlan> MyDataAdministrator.Application.Abstractions.UseCases.ICompareSchemaUseCase.Execute(SchemaSnapshot desired, SchemaSnapshot current, bool keepExtraTables)
    {
        LastCompare = (desired, current);
        return CompareResult;
    }

    /// <summary>What the DDL generation returns; the last request is kept.</summary>
    public Result<SchemaScript> ScriptResult { get; set; } = new SchemaScript([new("CREATE TABLE t", "t", false)], []);

    /// <summary>Snapshot and connector of the last generation.</summary>
    public (SchemaSnapshot Model, string Target)? LastScript { get; private set; }

    Result<SchemaScript> IGenerateSchemaScriptUseCase.Execute(SchemaSnapshot model, string targetConnectorId)
    {
        LastScript = (model, targetConnectorId);
        return ScriptResult;
    }

    /// <summary>What the schema read returns; <see cref="SchemaError"/> makes it fail.</summary>
    public SchemaSnapshot Schema { get; set; } = new("fake", "1.0", "db", [], []);

    /// <summary>When set, the schema read fails with it.</summary>
    public Error? SchemaError { get; set; }

    /// <summary>The session and schema of the last read.</summary>
    public (Guid Session, string? Schema)? LastSchemaRead { get; private set; }

    Task<Result<SchemaSnapshot>> IReadSchemaUseCase.ExecuteAsync(Guid sessionId, string? schema, CancellationToken cancellationToken)
    {
        LastSchemaRead = (sessionId, schema);
        return Task.FromResult(SchemaError is null ? Result<SchemaSnapshot>.Success(Schema) : Result<SchemaSnapshot>.Failure(SchemaError));
    }

    public MyDataAdministrator.BuildingBlocks.Error? LocksError { get; set; }

    public List<MyDataAdministrator.Application.Contracts.Monitoring.SessionInfoDto> MonitorSessions { get; } =
    [
        new("7", "me", "db", "h", "active", 1, null, "select 1", true),
        new("8", "other", "db", "h", "idle", 90, null, "update t set a = 1", false),
    ];

    public List<MyDataAdministrator.Application.Contracts.Monitoring.KillSessionRequest> KillRequests { get; } = [];


    public int Executions { get; private set; }

    public List<MyDataAdministrator.Application.Contracts.Ai.AiContextRequest> AiPrepared { get; } = [];

    public List<MyDataAdministrator.Application.Contracts.Ai.AiSendRequest> AiSent { get; } = [];

    public bool AiNeedsConsent { get; set; }

    public List<MyDataAdministrator.Application.Contracts.Ai.AiCodeBlockDto> AiBlocks { get; } = [];

    Task<Result<MyDataAdministrator.Application.Contracts.Ai.AiPreviewDto>> MyDataAdministrator.Application.Abstractions.UseCases.IAiAssistantUseCases.PrepareAsync(MyDataAdministrator.Application.Contracts.Ai.AiContextRequest request, CancellationToken cancellationToken)
    {
        AiPrepared.Add(request);
        return Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Ai.AiPreviewDto>.Success(new MyDataAdministrator.Application.Contracts.Ai.AiPreviewDto(
            request.ProviderId, "P", "localhost:11434", AiNeedsConsent, AiNeedsConsent, "m", [new("user", request.Instruction)], 1, 1, 0, false, false, "token")));
    }

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IAiAssistantUseCases.GrantConsentAsync(Guid providerId, CancellationToken cancellationToken)
    {
        AiNeedsConsent = false;
        return Task.FromResult(Result.Success());
    }

    Task<Result<MyDataAdministrator.Application.Contracts.Ai.AiAnswerDto>> MyDataAdministrator.Application.Abstractions.UseCases.IAiAssistantUseCases.SendAsync(MyDataAdministrator.Application.Contracts.Ai.AiSendRequest request, MyDataAdministrator.Application.Abstractions.Ai.IAiTextSink? sink, CancellationToken cancellationToken)
    {
        AiSent.Add(request);
        return Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Ai.AiAnswerDto>.Success(new MyDataAdministrator.Application.Contracts.Ai.AiAnswerDto("answer", "m", [.. AiBlocks])));
    }

    /// <summary>AI settings and providers kept in memory.</summary>
    public MyDataAdministrator.Application.Contracts.Ai.AiSettingsDto AiSettings { get; set; } = MyDataAdministrator.Application.Contracts.Ai.AiSettingsDto.Default;

    public List<MyDataAdministrator.Application.Contracts.Ai.AiProviderDto> AiProviders { get; } = [];

    Task<Result<MyDataAdministrator.Application.Contracts.Ai.AiSettingsDto>> MyDataAdministrator.Application.Abstractions.UseCases.IAiProviderUseCases.GetSettingsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Ai.AiSettingsDto>.Success(AiSettings));

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IAiProviderUseCases.SaveSettingsAsync(MyDataAdministrator.Application.Contracts.Ai.AiSettingsDto settings, CancellationToken cancellationToken)
    {
        AiSettings = settings;
        return Task.FromResult(Result.Success());
    }

    Task<Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Ai.AiProviderDto>>> MyDataAdministrator.Application.Abstractions.UseCases.IAiProviderUseCases.ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Ai.AiProviderDto>>.Success([.. AiProviders]));

    Task<Result<IReadOnlyDictionary<string, bool>>> MyDataAdministrator.Application.Abstractions.UseCases.IAiProviderUseCases.DetectLocalAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyDictionary<string, bool>>.Success(new Dictionary<string, bool>()));

    Task<Result<MyDataAdministrator.Application.Contracts.Ai.AiProviderDto>> MyDataAdministrator.Application.Abstractions.UseCases.IAiProviderUseCases.SaveAsync(MyDataAdministrator.Application.Contracts.Ai.SaveAiProviderRequest request, CancellationToken cancellationToken)
    {
        var saved = new MyDataAdministrator.Application.Contracts.Ai.AiProviderDto(request.Id ?? Guid.NewGuid(), request.Kind, request.DisplayName, request.Endpoint, request.Model, false, request.ApiKey is { Length: > 0 });
        AiProviders.RemoveAll(p => p.Id == saved.Id);
        AiProviders.Add(saved);
        return Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Ai.AiProviderDto>.Success(saved));
    }

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IAiProviderUseCases.DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        AiProviders.RemoveAll(p => p.Id == id);
        return Task.FromResult(Result.Success());
    }

    Task<Result<IReadOnlyList<string>>> MyDataAdministrator.Application.Abstractions.UseCases.IAiProviderUseCases.ListLocalModelsAsync(string kind, string endpoint, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<string>>.Success([]));

    Task<Result<IReadOnlyList<string>>> MyDataAdministrator.Application.Abstractions.UseCases.IAiProviderUseCases.ListModelsAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<string>>.Success(["model-a", "model-b"]));

    public List<MyDataAdministrator.Application.Contracts.Backup.BackupRequest> BackupRequests { get; } = [];

    public FakePathPicker Paths { get; } = new();

    public MyDataAdministrator.Application.Contracts.Backup.BackupSupportDto BackupSupport { get; set; } =
        new(true, true, false, false, "sqlite", "SQLite", [], null);

    public string? ToolFolder { get; private set; }

    Task<Result<MyDataAdministrator.Application.Contracts.Backup.BackupSupportDto>> MyDataAdministrator.Application.Abstractions.UseCases.IBackupUseCases.DescribeAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Backup.BackupSupportDto>.Success(BackupSupport));

    Task<Result<Unit>> IBackupUseCases.DownloadToolsAsync(Guid sessionId, IProgress<long>? progress, CancellationToken cancellationToken) => Task.FromResult<Result<Unit>>(Unit.Value);

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IBackupUseCases.SetToolFolderAsync(Guid sessionId, string folder, CancellationToken cancellationToken)
    {
        ToolFolder = folder;
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }

    Task<Result<MyDataAdministrator.Application.Contracts.Backup.BackupPreviewDto>> MyDataAdministrator.Application.Abstractions.UseCases.IBackupUseCases.PreviewAsync(MyDataAdministrator.Application.Contracts.Backup.BackupPreviewRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Backup.BackupPreviewDto>.Success(new(["VACUUM INTO 'x'"], false)));

    Task<Result<MyDataAdministrator.Application.Contracts.Backup.BackupResultDto>> MyDataAdministrator.Application.Abstractions.UseCases.IBackupUseCases.RunAsync(MyDataAdministrator.Application.Contracts.Backup.BackupRequest request, CancellationToken cancellationToken)
    {
        BackupRequests.Add(request);
        return Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Backup.BackupResultDto>.Success(request.ConfirmationToken is null
            ? new(false, "query.confirmation_required", "confirm", null, new("tok", request.Path, "Administrative", request.Kind == "restore", false, DateTimeOffset.UtcNow.AddMinutes(2)))
            : new(true, null, null, true, null)));
    }

    Task<Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Backup.BackupRunDto>>> MyDataAdministrator.Application.Abstractions.UseCases.IBackupUseCases.ListRunsAsync(Guid? connectionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Backup.BackupRunDto>>.Success([]));

    public List<MyDataAdministrator.Application.Contracts.Monitoring.CreateAlertRuleRequest> CreatedRules { get; } = [];

    public bool RulesAreFiring { get; set; }

    public List<Guid> DismissedRules { get; } = [];

    public List<Guid?> EventQueries { get; } = [];

    public List<MyDataAdministrator.Application.Contracts.Monitoring.AlertEventDto> AlertEvents { get; } = [];

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IAlertUseCases.DismissAsync(Guid ruleId, CancellationToken cancellationToken)
    {
        DismissedRules.Add(ruleId);
        return Task.FromResult(Result.Success());
    }

    Task<Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Monitoring.AlertRuleDto>>> MyDataAdministrator.Application.Abstractions.UseCases.IAlertUseCases.ListRulesAsync(Guid? connectionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Monitoring.AlertRuleDto>>.Success(CreatedRules.Select(r => new MyDataAdministrator.Application.Contracts.Monitoring.AlertRuleDto(Guid.NewGuid(), r.ConnectionId, r.Metric, r.Comparator, r.Threshold, r.WindowSeconds, true, RulesAreFiring, null)).ToArray()));

    Task<Result<MyDataAdministrator.Application.Contracts.Monitoring.AlertRuleDto>> MyDataAdministrator.Application.Abstractions.UseCases.IAlertUseCases.CreateRuleAsync(MyDataAdministrator.Application.Contracts.Monitoring.CreateAlertRuleRequest request, CancellationToken cancellationToken)
    {
        CreatedRules.Add(request);
        return Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Monitoring.AlertRuleDto>.Success(new(Guid.NewGuid(), request.ConnectionId, request.Metric, request.Comparator, request.Threshold, request.WindowSeconds, true, false, null)));
    }

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IAlertUseCases.SetEnabledAsync(Guid ruleId, bool enabled, CancellationToken cancellationToken) => Task.FromResult(Result.Success());

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IAlertUseCases.SilenceAsync(Guid ruleId, TimeSpan? duration, CancellationToken cancellationToken) => Task.FromResult(Result.Success());

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IAlertUseCases.DeleteRuleAsync(Guid ruleId, CancellationToken cancellationToken) => Task.FromResult(Result.Success());

    Task<Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Monitoring.AlertEventDto>>> MyDataAdministrator.Application.Abstractions.UseCases.IAlertUseCases.ListEventsAsync(Guid? connectionId, CancellationToken cancellationToken)
    {
        EventQueries.Add(connectionId);
        return Task.FromResult(Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Monitoring.AlertEventDto>>.Success(AlertEvents.ToArray()));
    }

    Task<Result<int>> MyDataAdministrator.Application.Abstractions.UseCases.IAlertUseCases.EvaluateAsync(Guid sessionId, CancellationToken cancellationToken) => Task.FromResult(Result<int>.Success(0));

    Task<Result<int>> MyDataAdministrator.Application.Abstractions.UseCases.IAlertUseCases.PurgeAsync(CancellationToken cancellationToken) => Task.FromResult(Result<int>.Success(0));

    public List<string> Explained { get; } = [];

    Task<Result<MyDataAdministrator.Application.Contracts.Monitoring.TopQueriesDto>> MyDataAdministrator.Application.Abstractions.UseCases.IQueryAnalysisUseCases.ListTopQueriesAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Monitoring.TopQueriesDto>.Success(new([new("select 1", 3, 12.5, 4.1, 3)], "server", "cumulative", DateTimeOffset.UtcNow)));

    Task<Result<MyDataAdministrator.Application.Contracts.Monitoring.PlanDto>> MyDataAdministrator.Application.Abstractions.UseCases.IQueryAnalysisUseCases.ExplainAsync(MyDataAdministrator.Application.Contracts.Monitoring.ExplainRequest request, CancellationToken cancellationToken)
    {
        Explained.Add(request.Statement);
        return Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Monitoring.PlanDto>.Success(new(["Seq Scan on t"], "server")));
    }

    /// <summary>The tree the plan view receives.</summary>
    public MyDataAdministrator.Application.Abstractions.Connectors.PlanNode? PlanRoot { get; set; } =
        new("Seq Scan", "t", null, 3, 1.5, [new("Filter", "(a = 1)")], []);

    Task<Result<MyDataAdministrator.Application.Contracts.Monitoring.PlanTreeDto>> MyDataAdministrator.Application.Abstractions.UseCases.IQueryAnalysisUseCases.ExplainTreeAsync(MyDataAdministrator.Application.Contracts.Monitoring.ExplainRequest request, CancellationToken cancellationToken)
    {
        Explained.Add(request.Statement);
        return Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Monitoring.PlanTreeDto>.Success(new(PlanRoot, "raw plan", "server")));
    }

    Task<Result<MyDataAdministrator.Application.Contracts.Monitoring.IndexFindingsDto>> MyDataAdministrator.Application.Abstractions.UseCases.IQueryAnalysisUseCases.ListIndexFindingsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Monitoring.IndexFindingsDto>.Success(new([new("unused", "public.ix_a", "on t", 0)], "server", DateTimeOffset.UtcNow)));

    public int MetricsCollected { get; private set; }

    public MyDataAdministrator.Application.Contracts.Monitoring.MetricsReportDto MetricsReport { get; set; } = new(
        [new("connections", "count", "instantaneous", [new(DateTimeOffset.UtcNow.AddMinutes(-1), 3), new(DateTimeOffset.UtcNow, 5)], 5, 2)], "server", null, 30);

    Task<Result<int>> MyDataAdministrator.Application.Abstractions.UseCases.IMetricsUseCases.CollectAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        MetricsCollected++;
        return Task.FromResult(Result<int>.Success(1));
    }

    Task<Result<MyDataAdministrator.Application.Contracts.Monitoring.MetricsReportDto>> MyDataAdministrator.Application.Abstractions.UseCases.IMetricsUseCases.GetReportAsync(Guid sessionId, TimeSpan window, CancellationToken cancellationToken) =>
        Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Monitoring.MetricsReportDto>.Success(MetricsReport));

    Task<Result<int>> MyDataAdministrator.Application.Abstractions.UseCases.IMetricsUseCases.PurgeAsync(CancellationToken cancellationToken) => Task.FromResult(Result<int>.Success(0));

    Task<Result<MyDataAdministrator.Application.Contracts.Monitoring.SessionsSnapshotDto>> MyDataAdministrator.Application.Abstractions.UseCases.IMonitoringUseCases.ListSessionsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Monitoring.SessionsSnapshotDto>.Success(new(MonitorSessions.ToArray(), "server", "instantaneous", DateTimeOffset.UtcNow)));

    Task<Result<MyDataAdministrator.Application.Contracts.Monitoring.LocksSnapshotDto>> MyDataAdministrator.Application.Abstractions.UseCases.IMonitoringUseCases.ListLocksAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(LocksError is { } error
            ? Result<MyDataAdministrator.Application.Contracts.Monitoring.LocksSnapshotDto>.Failure(error)
            : Result<MyDataAdministrator.Application.Contracts.Monitoring.LocksSnapshotDto>.Success(new([], "server", "instantaneous", DateTimeOffset.UtcNow)));

    Task<Result<MyDataAdministrator.Application.Contracts.Monitoring.KillSessionResultDto>> MyDataAdministrator.Application.Abstractions.UseCases.IMonitoringUseCases.KillSessionAsync(
        MyDataAdministrator.Application.Contracts.Monitoring.KillSessionRequest request, CancellationToken cancellationToken)
    {
        KillRequests.Add(request);
        var answer = request.ConfirmationToken is null
            ? new MyDataAdministrator.Application.Contracts.Monitoring.KillSessionResultDto(false, "query.confirmation_required", "confirm", new MyDataAdministrator.Application.Contracts.Queries.ConfirmationRequestDto("tok", request.TargetSessionId, "Administrative", true, false, DateTimeOffset.UtcNow.AddMinutes(2)))
            : new MyDataAdministrator.Application.Contracts.Monitoring.KillSessionResultDto(true, null, null, null);
        return Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Monitoring.KillSessionResultDto>.Success(answer));
    }

    public MyDataAdministrator.Application.Contracts.Appearance.AppearanceSettingsDto Appearance { get; set; } = MyDataAdministrator.Application.Contracts.Appearance.AppearanceSettingsDto.Default;

    public IReadOnlyList<Guid> HiddenConnections { get; set; } = [];

    Task<Result<IReadOnlyList<Guid>>> MyDataAdministrator.Application.Abstractions.UseCases.IAppearanceUseCases.GetHiddenConnectionsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<Guid>>.Success(HiddenConnections));

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IAppearanceUseCases.SaveHiddenConnectionsAsync(IReadOnlyList<Guid> connectionIds, CancellationToken cancellationToken)
    {
        HiddenConnections = connectionIds;
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }

    public List<string> Groups { get; } = [];

    public List<string> HiddenGroups { get; } = [];

    Task<Result<IReadOnlyList<string>>> MyDataAdministrator.Application.Abstractions.UseCases.IAppearanceUseCases.GetHiddenGroupsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<Result<IReadOnlyList<string>>>(HiddenGroups.ToArray());

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IAppearanceUseCases.SaveHiddenGroupsAsync(IReadOnlyList<string> groups, CancellationToken cancellationToken)
    {
        HiddenGroups.Clear();
        HiddenGroups.AddRange(groups);
        return Task.FromResult<Result<Unit>>(Unit.Value);
    }

    Task<Result<IReadOnlyList<string>>> MyDataAdministrator.Application.Abstractions.UseCases.IAppearanceUseCases.GetGroupsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<Result<IReadOnlyList<string>>>(Groups.ToArray());

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IAppearanceUseCases.SaveGroupsAsync(IReadOnlyList<string> groups, CancellationToken cancellationToken)
    {
        Groups.Clear();
        Groups.AddRange(groups);
        return Task.FromResult<Result<Unit>>(Unit.Value);
    }

    Task<Result<MyDataAdministrator.Application.Contracts.Appearance.AppearanceSettingsDto>> MyDataAdministrator.Application.Abstractions.UseCases.IAppearanceUseCases.GetAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Appearance.AppearanceSettingsDto>.Success(Appearance));

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IAppearanceUseCases.SaveAsync(MyDataAdministrator.Application.Contracts.Appearance.AppearanceSettingsDto settings, CancellationToken cancellationToken)
    {
        Appearance = settings;
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }

    public IReadOnlyDictionary<string, string> Shortcuts { get; private set; } = new Dictionary<string, string>();

    Task<Result<IReadOnlyDictionary<string, string>>> MyDataAdministrator.Application.Abstractions.UseCases.IShortcutUseCases.GetAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyDictionary<string, string>>.Success(Shortcuts));

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IShortcutUseCases.SaveAsync(IReadOnlyDictionary<string, string> changes, CancellationToken cancellationToken)
    {
        Shortcuts = changes;
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }

    public List<MyDataAdministrator.Application.Contracts.Audit.AuditEventDto> AuditEvents { get; } = [];

    public MyDataAdministrator.Application.Contracts.Audit.AuditSettingsDto AuditSettings { get; set; } = new(true, 7, 1_500);

    Task<Result<int>> MyDataAdministrator.Application.Abstractions.UseCases.IAuditUseCases.PurgeAsync(CancellationToken cancellationToken) => Task.FromResult(Result<int>.Success(0));

    Task<Result<int>> MyDataAdministrator.Application.Abstractions.UseCases.IAuditUseCases.CountAsync(
        MyDataAdministrator.Application.Contracts.Audit.AuditFilter filter, CancellationToken cancellationToken) =>
        Task.FromResult(Result<int>.Success(AuditEvents.Count));

    Task<Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Audit.AuditEventDto>>> MyDataAdministrator.Application.Abstractions.UseCases.IAuditUseCases.ListAsync(
        MyDataAdministrator.Application.Contracts.Audit.AuditFilter filter, int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<MyDataAdministrator.Application.Contracts.Audit.AuditEventDto>>.Success(AuditEvents.Skip(skip).Take(take).ToArray()));

    Task<Result<int>> MyDataAdministrator.Application.Abstractions.UseCases.IAuditUseCases.ClearAsync(Guid? connectionId, CancellationToken cancellationToken)
    {
        var count = AuditEvents.Count;
        AuditEvents.Clear();
        return Task.FromResult(Result<int>.Success(count));
    }

    Task<Result<MyDataAdministrator.Application.Contracts.Audit.AuditSettingsDto>> MyDataAdministrator.Application.Abstractions.UseCases.IAuditUseCases.GetSettingsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<MyDataAdministrator.Application.Contracts.Audit.AuditSettingsDto>.Success(AuditSettings));

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IAuditUseCases.SaveSettingsAsync(MyDataAdministrator.Application.Contracts.Audit.AuditSettingsDto settings, CancellationToken cancellationToken)
    {
        AuditSettings = settings;
        return Task.FromResult(Result.Success());
    }

    public List<MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest> AdminRequests { get; } = [];

    public Func<MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest, Result<MyDataAdministrator.Application.Contracts.Admin.AdminPreviewDto>> AdminPreview { get; set; } =
        _ => Error.Unsupported("capability.unsupported", "No.");

    public Func<MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest, Result<MyDataAdministrator.Application.Contracts.Admin.AdminResultDto>> AdminRun { get; set; } =
        _ => Error.Unsupported("capability.unsupported", "No.");

    Task<Result<MyDataAdministrator.Application.Contracts.Admin.AdminPreviewDto>> MyDataAdministrator.Application.Abstractions.UseCases.IPreviewAdminActionUseCase.ExecuteAsync(
        MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(AdminPreview(request));

    Task<Result<MyDataAdministrator.Application.Contracts.Admin.AdminResultDto>> MyDataAdministrator.Application.Abstractions.UseCases.IExecuteAdminActionUseCase.ExecuteAsync(
        MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest request, CancellationToken cancellationToken)
    {
        AdminRequests.Add(request);
        return Task.FromResult(AdminRun(request));
    }

    public List<MyDataAdministrator.Application.Contracts.Import.ImportRequest> ImportRequests { get; } = [];

    public Func<MyDataAdministrator.Application.Contracts.Import.ImportRequest, Result<MyDataAdministrator.Application.Contracts.Import.ImportReportDto>> ImportData { get; set; } =
        _ => Error.Unsupported("capability.unsupported", "No.");

    public Func<MyDataAdministrator.Application.Contracts.Import.ImportPreviewRequest, Result<MyDataAdministrator.Application.Contracts.Import.ImportPreviewDto>> ImportPreview { get; set; } =
        _ => Error.Unsupported("capability.unsupported", "No.");

    Task<Result<MyDataAdministrator.Application.Contracts.Import.ImportPreviewDto>> MyDataAdministrator.Application.Abstractions.UseCases.IPreviewImportUseCase.ExecuteAsync(
        MyDataAdministrator.Application.Contracts.Import.ImportPreviewRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(ImportPreview(request));

    public List<MyDataAdministrator.Application.Contracts.Import.ImportReportExportRequest> Reports { get; } = [];

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IExportImportReportUseCase.ExecuteAsync(
        MyDataAdministrator.Application.Contracts.Import.ImportReportExportRequest request, CancellationToken cancellationToken)
    {
        Reports.Add(request);
        return Task.FromResult(Result.Success());
    }

    Task<Result<MyDataAdministrator.Application.Contracts.Import.ImportReportDto>> MyDataAdministrator.Application.Abstractions.UseCases.IImportDataUseCase.ExecuteAsync(
        MyDataAdministrator.Application.Contracts.Import.ImportRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ImportRequests.Add(request);
        return Task.FromResult(ImportData(request));
    }

    public List<MyDataAdministrator.Application.Contracts.Editing.ApplyDataChangesRequest> EditRequests { get; } = [];

    public Func<MyDataAdministrator.Application.Contracts.Editing.ApplyDataChangesRequest, Result<MyDataAdministrator.Application.Contracts.Editing.DataChangesResultDto>> ApplyChanges { get; set; } =
        _ => new MyDataAdministrator.Application.Contracts.Editing.DataChangesResultDto(true, 1, true, null, null, null, null);

    Task<Result<MyDataAdministrator.Application.Contracts.Editing.DataChangesResultDto>> MyDataAdministrator.Application.Abstractions.UseCases.IApplyDataChangesUseCase.ExecuteAsync(
        MyDataAdministrator.Application.Contracts.Editing.ApplyDataChangesRequest request, CancellationToken cancellationToken)
    {
        EditRequests.Add(request);
        return Task.FromResult(ApplyChanges(request));
    }

    public List<MyDataAdministrator.Application.Contracts.Export.ExportRequest> ExportRequests { get; } = [];

    public Func<MyDataAdministrator.Application.Contracts.Export.ExportRequest, Result<MyDataAdministrator.Application.Contracts.Export.ExportReportDto>> Export { get; set; } =
        _ => new MyDataAdministrator.Application.Contracts.Export.ExportReportDto(3, false, 2048, 5, []);

    Task<Result<MyDataAdministrator.Application.Contracts.Export.ExportReportDto>> IExportDataUseCase.ExecuteAsync(
        MyDataAdministrator.Application.Contracts.Export.ExportRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ExportRequests.Add(request);
        return Task.FromResult(Export(request));
    }

    public List<MyDataAdministrator.Application.Contracts.Browsing.BrowseTableRequest> BrowseRequests { get; } = [];

    public Func<MyDataAdministrator.Application.Contracts.Browsing.BrowseTableRequest, Result<MyDataAdministrator.Application.Contracts.Browsing.DataPageDto>> Browse { get; set; } =
        _ => Error.Unsupported("capability.unsupported", "No.");

    Task<Result<MyDataAdministrator.Application.Contracts.Browsing.DataPageDto>> IBrowseTableDataUseCase.ExecuteAsync(
        MyDataAdministrator.Application.Contracts.Browsing.BrowseTableRequest request, CancellationToken cancellationToken)
    {
        BrowseRequests.Add(request);
        return Task.FromResult(Browse(request));
    }

    public List<EditorDraftDto> Drafts { get; set; } = [];

    private readonly object _savedDraftsLock = new();
    private readonly List<IReadOnlyList<EditorDraftDto>> _savedDrafts = [];

    /// <summary>
    /// The batches saved so far, as a snapshot. The save runs on a thread-pool continuation while the test
    /// polls from its own thread, so the list is only touched under a lock (a bare <see cref="List{T}"/>
    /// can show a not yet stored <c>null</c> element to a concurrent reader).
    /// </summary>
    public IReadOnlyList<IReadOnlyList<EditorDraftDto>> SavedDrafts
    {
        get
        {
            lock (_savedDraftsLock)
            {
                return _savedDrafts.ToArray();
            }
        }
    }

    Task<Result<IReadOnlyList<EditorDraftDto>>> IEditorDraftUseCases.ListAsync(Guid connectionId, string? database, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<EditorDraftDto>>.Success(Drafts.ToArray()));

    Task<Result<Unit>> IEditorDraftUseCases.SaveAsync(Guid connectionId, string? database, string connectorId, IReadOnlyList<EditorDraftDto> tabs, CancellationToken cancellationToken)
    {
        lock (_savedDraftsLock)
        {
            _savedDrafts.Add(tabs);
        }

        return Task.FromResult(Result.Success());
    }

    public List<QueryHistoryEntryDto> History { get; } = [];

    public QueryHistorySettingsDto HistorySettings { get; set; } = new("Full", 90, 10_000);

    public QueryHistorySettingsDto? SavedHistorySettings { get; private set; }

    Task<Result<int>> IQueryHistoryUseCases.CountAsync(Guid? connectionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<int>.Success(History.Count(e => connectionId is null || e.ConnectionId == connectionId)));

    Task<Result<IReadOnlyList<QueryHistoryEntryDto>>> IQueryHistoryUseCases.ListAsync(Guid? connectionId, int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<QueryHistoryEntryDto>>.Success(
            [.. History.Where(e => connectionId is null || e.ConnectionId == connectionId).Skip(skip).Take(take)]));

    Task<Result<Unit>> IQueryHistoryUseCases.DeleteEntryAsync(Guid entryId, CancellationToken cancellationToken)
    {
        History.RemoveAll(e => e.Id == entryId);
        return Task.FromResult(Result.Success());
    }

    Task<Result<int>> IQueryHistoryUseCases.ClearAsync(Guid? connectionId, CancellationToken cancellationToken)
    {
        var removed = History.RemoveAll(e => connectionId is null || e.ConnectionId == connectionId);
        return Task.FromResult(Result<int>.Success(removed));
    }

    Task<Result<QueryHistorySettingsDto>> IQueryHistoryUseCases.GetSettingsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<QueryHistorySettingsDto>.Success(HistorySettings));

    Task<Result<Unit>> IQueryHistoryUseCases.SaveSettingsAsync(QueryHistorySettingsDto settings, CancellationToken cancellationToken)
    {
        SavedHistorySettings = settings;
        return Task.FromResult(Result.Success());
    }

    Task<Result<int>> IQueryHistoryUseCases.PurgeAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<int>.Success(0));

    public List<UpdateConnectionRequest> Updated { get; } = [];

    public List<(Guid Id, string Name)> Duplicated { get; } = [];

    public List<Guid> Deleted { get; } = [];

    public Error? DeleteError { get; set; }

    public Func<string, Result<string>> CreateScript { get; set; } = id => $"CREATE TABLE {id};";

    public List<ConnectionProfileDto> Connections { get; set; } = [];

    public Error? ListError { get; set; }

    public List<CreateConnectionRequest> Created { get; } = [];

    public Error? CreateError { get; set; }

    public Result<ConnectionTestDto> TestResult { get; set; } = new ConnectionTestDto(true, "app.db", "3.46.1", 4, null, null);

    public Error? OpenError { get; set; }

    public List<Guid> Closed { get; } = [];

    public Error? CloseError { get; set; }

    public Func<QueryExecutionRequest, CancellationToken, Task<Result<QueryExecutionSummaryDto>>> Execute { get; set; } =
        (_, _) => Task.FromResult<Result<QueryExecutionSummaryDto>>(Summary());

    public Dictionary<string, IReadOnlyList<DatabaseObject>> Metadata { get; } = [];

    /// <summary>Replaces the listed connectors, to choose how the explorer lays the objects out.</summary>
    public IReadOnlyList<ConnectorDto>? Connectors { get; set; }

    public List<string?> MetadataRequests { get; } = [];

    // What the folder of indexes of a schema or of the root lists; a request of it fails with IndexFailure when set.
    public Dictionary<string, List<DatabaseObject>> Indexes { get; } = [];

    public List<string?> IndexRequests { get; } = [];

    public Error? IndexFailure { get; set; }

    // Fails the reading of the objects themselves.
    public Error? MetadataFailure { get; set; }

    public static QueryExecutionSummaryDto Summary(params QueryResultPageDto[] pages) =>
        new(Guid.NewGuid(), true, 12, pages.Length == 0 ? 3 : null, null, null, pages);

    public static DatabaseObject Object(string id, string name, DatabaseObjectKind kind, string? type = null, bool? pk = null) =>
        new(id, name, kind, null, null, type, null, pk, type, new Dictionary<string, string?>());

    Task<Result<IReadOnlyList<ConnectionProfileDto>>> IListConnectionsUseCase.ExecuteAsync(CancellationToken cancellationToken) =>
        Task.FromResult(ListError is null
            ? Result<IReadOnlyList<ConnectionProfileDto>>.Success([.. Connections])
            : Result<IReadOnlyList<ConnectionProfileDto>>.Failure(ListError));

    IReadOnlyList<ConnectorDto> IListConnectorsUseCase.Execute() => Connectors ??
        [new ConnectorDto("sqlite", "SQLite", "Relational", ["None"]), new ConnectorDto("pg", "PostgreSQL", "Relational", ["UsernamePassword", "Integrated"])];

    Task<Result<ConnectionProfileDto>> ICreateConnectionUseCase.ExecuteAsync(CreateConnectionRequest request, CancellationToken cancellationToken)
    {
        if (CreateError is not null)
        {
            return Task.FromResult(Result<ConnectionProfileDto>.Failure(CreateError));
        }

        Created.Add(request);
        var dto = new ConnectionProfileDto(
            Guid.NewGuid(), request.Name, request.ConnectorId, request.Environment, request.Authentication, request.Endpoint,
            request.DatabaseOrCatalog, request.UserName, request.ReadOnly, request.RequireTls, request.ConnectTimeoutSeconds,
            request.SecretValue is not null);
        Connections.Add(dto);
        return Task.FromResult(Result<ConnectionProfileDto>.Success(dto));
    }

    Task<Result<ConnectionTestDto>> ITestConnectionUseCase.ExecuteAsync(Guid connectionId, CancellationToken cancellationToken) =>
        Task.FromResult(TestResult);

    // The database asked for by each session opened; null is the connection's own.
    public List<string?> OpenedDatabases { get; } = [];

    // What every catalog folder lists, by name.
    public List<string> CatalogNames { get; } = [];

    // The user or role the security tab reads, and what it was granted.
    public PrincipalDetailsDto? Principal { get; set; }

    // Each password saved in the vault for the connection.
    public List<(string? UserName, string Password)> VaultUpdates { get; } = [];

    public List<IReadOnlyList<AccessChange>> AppliedChanges { get; } = [];

    Task<Result<AccessFeatures>> IAccessControlUseCases.GetFeaturesAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<AccessFeatures>.Success(new AccessFeatures(
            [],
            new Dictionary<string, IReadOnlyList<string>> { ["schema"] = ["USAGE", "CREATE"], ["table"] = ["SELECT", "INSERT"], ["database"] = ["CONNECT"] },
            true,
            [])));

    Task<Result<IReadOnlyList<PrincipalDto>>> IAccessControlUseCases.ListPrincipalsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<PrincipalDto>>.Success([Principal!.Principal]));

    Task<Result<PrincipalDetailsDto>> IAccessControlUseCases.GetPrincipalAsync(Guid sessionId, string name, string? scope, CancellationToken cancellationToken) =>
        Task.FromResult(Result<PrincipalDetailsDto>.Success(Principal!));

    Task<Result<AccessPreviewDto>> IAccessControlUseCases.PreviewAsync(Guid sessionId, IReadOnlyList<AccessChange> changes, CancellationToken cancellationToken) =>
        Task.FromResult(Result<AccessPreviewDto>.Success(new AccessPreviewDto(
            ["..."], false, true, [], new ConfirmationRequestDto("token", "t", "Administrative", false, false, DateTimeOffset.UtcNow.AddMinutes(1)))));

    Task<Result<AccessApplyResultDto>> IAccessControlUseCases.ApplyAsync(
        Guid sessionId, IReadOnlyList<AccessChange> changes, string confirmationToken, CancellationToken cancellationToken)
    {
        AppliedChanges.Add(changes);
        return Task.FromResult(Result<AccessApplyResultDto>.Success(new AccessApplyResultDto(true, changes.Count, changes.Count, null, null)));
    }

    Task<Result<Unit>> IUpdateConnectionPasswordUseCase.ExecuteAsync(Guid connectionId, string? userName, string password, CancellationToken cancellationToken)
    {
        VaultUpdates.Add((userName, password));
        return Task.FromResult(Result.Success());
    }

    IReadOnlyList<CatalogFolder> ICatalogUseCases.Folders(Guid sessionId) => [];

    Task<Result<CatalogListing>> ICatalogUseCases.ListAsync(Guid sessionId, CatalogFolderKind folder, CancellationToken cancellationToken) =>
        Task.FromResult(Result<CatalogListing>.Success(new CatalogListing([.. CatalogNames.Select(n => new CatalogItem(n, n, null, []))], false)));

    Task<Result<string?>> ICatalogUseCases.GetDefinitionAsync(Guid sessionId, CatalogFolderKind folder, string itemKey, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<Result<CatalogPreviewDto>> ICatalogUseCases.PreviewAsync(CatalogActionRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<Result<CatalogResultDto>> ICatalogUseCases.ExecuteAsync(CatalogActionRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<Result<SessionDescriptor>> IOpenSessionUseCase.ExecuteAsync(Guid connectionId, string? database, CancellationToken cancellationToken)
    {
        OpenedDatabases.Add(database);
        return Task.FromResult(OpenError is null
            ? Result<SessionDescriptor>.Success(new SessionDescriptor(
                SessionId.New(), new ConnectionId(connectionId), new ConnectorId("sqlite"), "app.db", "3.46.1", DateTimeOffset.UnixEpoch, SessionState.Open))
            : Result<SessionDescriptor>.Failure(OpenError));
    }

    Task<Result<Unit>> ICloseSessionUseCase.ExecuteAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        Closed.Add(sessionId);
        return Task.FromResult(CloseError is null ? Result.Success() : Result.Failure(CloseError));
    }

    Task<Result<QueryExecutionSummaryDto>> IExecuteQueryUseCase.ExecuteAsync(
        QueryExecutionRequest request,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        Executions++;
        return Execute(request, cancellationToken);
    }

    Task<Result<IReadOnlyList<DatabaseObject>>> IListMetadataUseCase.ExecuteAsync(Guid sessionId, MetadataQuery query, CancellationToken cancellationToken)
    {
        // The folders read on their own: indexes, data types, aggregates and packages.
        if (query.Kind is DatabaseObjectKind.Index or DatabaseObjectKind.DataType or DatabaseObjectKind.Aggregate or DatabaseObjectKind.Package
            or DatabaseObjectKind.Synonym || (query.Kind == DatabaseObjectKind.Trigger && query.ParentId?.StartsWith("table/", StringComparison.Ordinal) != true))
        {
            IndexRequests.Add(query.ParentId);
            return Task.FromResult(IndexFailure is { } failure
                ? Result<IReadOnlyList<DatabaseObject>>.Failure(failure)
                : Result<IReadOnlyList<DatabaseObject>>.Success(
                    Indexes.TryGetValue(query.ParentId ?? string.Empty, out var indexes) ? [.. indexes.Where(i => i.Kind == query.Kind)] : []));
        }

        MetadataRequests.Add(query.ParentId);
        if (MetadataFailure is { } unreadable)
        {
            return Task.FromResult(Result<IReadOnlyList<DatabaseObject>>.Failure(unreadable));
        }

        return Task.FromResult(Result<IReadOnlyList<DatabaseObject>>.Success(
            Metadata.TryGetValue(query.ParentId ?? string.Empty, out var children) ? children : []));
    }

    public List<(Guid Id, string Name)> Renamed { get; } = [];

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.IRenameConnectionUseCase.ExecuteAsync(Guid id, string name, CancellationToken cancellationToken)
    {
        Renamed.Add((id, name));
        return Task.FromResult(Result.Success());
    }

    Task<Result<Unit>> MyDataAdministrator.Application.Abstractions.UseCases.ISetConnectionGroupUseCase.ExecuteAsync(Guid id, string? group, CancellationToken cancellationToken)
    {
        var index = Connections.FindIndex(c => c.Id == id);
        Connections[index] = Connections[index] with { Group = group };
        return Task.FromResult<Result<Unit>>(Unit.Value);
    }

    Task<Result<ConnectionProfileDto>> IUpdateConnectionUseCase.ExecuteAsync(UpdateConnectionRequest request, CancellationToken cancellationToken)
    {
        Updated.Add(request);
        var index = Connections.FindIndex(c => c.Id == request.Id);
        var dto = Connections[index] with
        {
            Name = request.Name,
            Environment = request.Environment,
            Endpoint = request.Endpoint,
            Group = request.Group,
            ReadOnly = request.ReadOnly,
            HasStoredSecret = request.Secret == SecretUpdate.Keep ? Connections[index].HasStoredSecret : request.Secret == SecretUpdate.Replace,
        };
        Connections[index] = dto;
        return Task.FromResult(Result<ConnectionProfileDto>.Success(dto));
    }

    Task<Result<ConnectionProfileDto>> IDuplicateConnectionUseCase.ExecuteAsync(Guid connectionId, string newName, CancellationToken cancellationToken)
    {
        Duplicated.Add((connectionId, newName));
        var dto = Connections.Single(c => c.Id == connectionId) with { Id = Guid.NewGuid(), Name = newName };
        Connections.Add(dto);
        return Task.FromResult(Result<ConnectionProfileDto>.Success(dto));
    }

    Task<Result<Unit>> IDeleteConnectionUseCase.ExecuteAsync(Guid connectionId, CancellationToken cancellationToken)
    {
        if (DeleteError is not null)
        {
            return Task.FromResult(Result.Failure(DeleteError));
        }

        Deleted.Add(connectionId);
        Connections.RemoveAll(c => c.Id == connectionId);
        return Task.FromResult(Result.Success());
    }

    Task<Result<string>> IGetCreateScriptUseCase.ExecuteAsync(Guid sessionId, string objectId, CancellationToken cancellationToken) =>
        Task.FromResult(CreateScript(objectId));
    public Task<Result<MeasuredPlanDto>> MeasureAsync(MeasurePlanRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}

/// <summary>Recognizes only "select * from customers" as a simple select.</summary>
internal sealed class FakeSimpleSelectAnalyzer : MyDataAdministrator.Application.Abstractions.Sql.ISimpleSelectAnalyzer
{
    public MyDataAdministrator.Application.Abstractions.Sql.SimpleSelectSource? Analyze(string connectorId, string sql) =>
        sql.Trim().Equals("select * from customers", StringComparison.OrdinalIgnoreCase)
            ? new MyDataAdministrator.Application.Abstractions.Sql.SimpleSelectSource(null, "customers")
            : null;
}

internal sealed class FakeFormatter : ISqlFormatter
{
    public string Apply(string dialectId, string sql, SqlTextTransform transform) => sql;
}

internal sealed class FakeLineBreaker : ISqlLineBreaker
{
    public SqlLineBreakResult Break(string dialectId, string sql, int maxLineLength) =>
        new(sql.Replace(", ", ",\n", StringComparison.Ordinal), 1, 5, Complete: true);
}

internal sealed class FakePathPicker : MyDataAdministrator.Presentation.ViewModels.Files.IPathPickerService
{
    public string? Path { get; set; }

    public Task<string?> PickSaveAsync(string suggestedName, CancellationToken cancellationToken) => Task.FromResult(Path);

    public Task<string?> PickOpenAsync(CancellationToken cancellationToken) => Task.FromResult(Path);

    public Task<string?> PickFolderAsync(CancellationToken cancellationToken) => Task.FromResult(Path);
}
