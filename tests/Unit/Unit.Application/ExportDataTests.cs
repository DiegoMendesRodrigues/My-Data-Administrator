using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.Application.DataExport;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Exporting a table or a query result to a file by streaming (RF-MDA-031, ADR-MDA-019).</summary>
public sealed class ExportDataTests : IDisposable
{
    private static readonly CapabilityDescriptor Export = new(CapabilityKeys.DataExport, CapabilityState.Complete);

    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FixedStatementClassifier _classifier = new();
    private readonly CollectingWriterFactory _writers = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "mda-export-" + Guid.NewGuid().ToString("N"));

    public ExportDataTests() => Directory.CreateDirectory(_folder);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string FilePath => Path.Combine(_folder, "out.csv");

    private ExportDataUseCase UseCase() =>
        new(_sessions, _classifier, SqlEngine.Splitter, SqlEngine.Dialects, _writers, new QueryExecutionLimits());

    private Guid Open(params CapabilityDescriptor[] capabilities) =>
        _sessions.Add(_connector, false, capabilities.Length == 0 ? [Export] : capabilities).Session.Descriptor.SessionId.Value;

    private static DatabaseObject Column(string name, string type, bool key = false) =>
        new($"column/main/t/{name}", name, DatabaseObjectKind.Column, "table/main/t", null, type, null, key, type, new Dictionary<string, string?>());

    private ExportRequest TableRequest(Guid session, bool overwrite = false, long? maxRows = null, ExportFormat format = ExportFormat.Csv) =>
        new(session, "table/main/t", null, [], [], null, format, new ExportOptions(), FilePath, overwrite, maxRows);

    private ExportRequest QueryRequest(Guid session, string sql) =>
        new(session, null, null, [], [], sql, ExportFormat.Csv, new ExportOptions(), FilePath, false);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Table_StreamsEveryRow_ToTheFile_AndReports()
    {
        _connector.Objects = [Column("a", "int", key: true), Column("b", "text")];
        var session = Open();

        var result = await UseCase().ExecuteAsync(TableRequest(session), null, Ct);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(3, result.Value.RowsWritten);
        Assert.False(result.Value.Truncated);
        Assert.True(File.Exists(FilePath));
        Assert.Equal("a,b|1,x|2,y|3,", await File.ReadAllTextAsync(FilePath, Ct));
        Assert.Single(Directory.GetFiles(_folder, "*", SearchOption.TopDirectoryOnly));
        Assert.Equal(["a", "b"], _connector.LastBrowseQuery!.Columns.Select(c => c.Name));
    }

    [Fact]
    public async Task RowLimit_StopsTheStream_AndMarksTheReportTruncated()
    {
        _connector.Objects = [Column("a", "int", key: true)];
        var session = Open();

        var result = await UseCase().ExecuteAsync(TableRequest(session, maxRows: 2), null, Ct);

        Assert.Equal(2, result.Value.RowsWritten);
        Assert.True(result.Value.Truncated);
    }

    [Fact]
    public async Task FormatCapacity_StopsTheStream_AndAddsAWarning()
    {
        _connector.Objects = [Column("a", "int", key: true)];
        _writers.Capacity = 2;
        var session = Open();

        var result = await UseCase().ExecuteAsync(TableRequest(session), null, Ct);

        Assert.Equal(2, result.Value.RowsWritten);
        Assert.True(result.Value.Truncated);
        Assert.Contains(result.Value.Warnings, w => w.Kind == "format_row_limit");
    }

    [Fact]
    public async Task ExistingFile_IsKept_UnlessOverwriteWasConfirmed()
    {
        _connector.Objects = [Column("a", "int", key: true)];
        await File.WriteAllTextAsync(FilePath, "old", Ct);
        var session = Open();

        var refused = await UseCase().ExecuteAsync(TableRequest(session), null, Ct);
        Assert.Equal("export.file_exists", refused.Error!.Code);
        Assert.Equal("old", await File.ReadAllTextAsync(FilePath, Ct));

        var replaced = await UseCase().ExecuteAsync(TableRequest(session, overwrite: true), null, Ct);
        Assert.True(replaced.IsSuccess);
        Assert.StartsWith("a,b", await File.ReadAllTextAsync(FilePath, Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failure_MidStream_RemovesTheTemporaryFile_AndKeepsTheOldOne()
    {
        _connector.Objects = [Column("a", "int", key: true)];
        _connector.StreamFailure = new Error("provider.boom", "boom", ErrorCategory.Provider);
        await File.WriteAllTextAsync(FilePath, "old", Ct);
        var session = Open();

        var result = await UseCase().ExecuteAsync(TableRequest(session, overwrite: true), null, Ct);

        Assert.True(result.IsFailure);
        Assert.Equal("old", await File.ReadAllTextAsync(FilePath, Ct));
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task Cancellation_ReturnsCancelled_AndLeavesNoFile()
    {
        _connector.Objects = [Column("a", "int", key: true)];
        var session = Open();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var result = await UseCase().ExecuteAsync(TableRequest(session), null, cts.Token);

        Assert.True(result.IsCancelled);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task WithoutTheCapability_NothingRuns()
    {
        var session = Open(new CapabilityDescriptor(CapabilityKeys.DataExport, CapabilityState.Unsupported));

        var result = await UseCase().ExecuteAsync(TableRequest(session), null, Ct);

        Assert.True(result.IsFailure);
        Assert.Null(_connector.LastStreamCommand);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task Query_MustBeOneRead()
    {
        var session = Open();

        var two = await UseCase().ExecuteAsync(QueryRequest(session, "select 1; select 2"), null, Ct);
        Assert.Equal("export.requires_single_read", two.Error!.Code);

        _classifier.Intent = StatementIntent.Write;
        var write = await UseCase().ExecuteAsync(QueryRequest(session, "delete from t"), null, Ct);
        Assert.Equal("export.requires_single_read", write.Error!.Code);
        Assert.Null(_connector.LastStreamCommand);

        _classifier.Intent = StatementIntent.Read;
        var ok = await UseCase().ExecuteAsync(QueryRequest(session, "select a from t"), null, Ct);
        Assert.True(ok.IsSuccess, ok.Error?.Message);
        Assert.True(_connector.LastStreamCommand!.IsReadOnlyIntent);
        Assert.Equal("select a from t", _connector.LastStreamCommand.Text);
    }

    [Fact]
    public async Task GeneratedCommand_ThatIsNotARead_IsNotRun()
    {
        _connector.Objects = [Column("a", "int", key: true)];
        _classifier.Intent = StatementIntent.Write;
        var session = Open();

        var result = await UseCase().ExecuteAsync(TableRequest(session), null, Ct);

        Assert.Equal("export.generated_not_read", result.Error!.Code);
        Assert.Null(_connector.LastStreamCommand);
    }

    [Fact]
    public async Task InsertFormat_NeedsATarget_ForAQuery_AndQuotesItForATable()
    {
        _connector.Objects = [Column("a", "int", key: true)];
        var session = Open();

        var missing = await UseCase().ExecuteAsync(QueryRequest(session, "select 1") with { Format = ExportFormat.Insert }, null, Ct);
        Assert.Equal("export.insert_target_required", missing.Error!.Code);

        var table = await UseCase().ExecuteAsync(TableRequest(session, format: ExportFormat.Insert), null, Ct);
        Assert.True(table.IsSuccess);
        Assert.Equal("\"main/t\"", _writers.LastOptions!.InsertTarget);
    }

    [Theory]
    [InlineData("relative.csv")]
    [InlineData("")]
    public async Task InvalidPath_IsRefused(string path)
    {
        var session = Open();

        var result = await UseCase().ExecuteAsync(TableRequest(session) with { FilePath = path }, null, Ct);

        Assert.Equal("export.path_invalid", result.Error!.Code);
    }

    [Fact]
    public async Task Request_NeedsExactlyOneSource()
    {
        var session = Open();

        var both = await UseCase().ExecuteAsync(TableRequest(session) with { Sql = "select 1" }, null, Ct);
        var none = await UseCase().ExecuteAsync(TableRequest(session) with { ObjectId = null }, null, Ct);

        Assert.Equal("export.request_invalid", both.Error!.Code);
        Assert.Equal("export.request_invalid", none.Error!.Code);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("close")]
    [InlineData("disk")]
    public async Task WhatStopsTheExportInTheMiddle_KeepsTheOldFile_AndLeavesNoTemporaryOne(string reason)
    {
        _connector.Objects = [Column("a", "int", key: true)];
        await File.WriteAllTextAsync(FilePath, "old", Ct);
        var lifetime = _sessions.Lifetime = new FakeLifetime();
        var session = Open();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _writers.OnRow = row =>
        {
            if (row == 2)
            {
                switch (reason)
                {
                    case "cancel": cts.Cancel(); break;
                    case "close": lifetime.Close(); break;
                    default: throw new IOException("There is not enough space on the disk.");
                }
            }
        };

        var result = await UseCase().ExecuteAsync(TableRequest(session, overwrite: true), null, cts.Token);

        Assert.True(result.IsFailure);
        Assert.Equal(reason != "disk", result.IsCancelled);
        Assert.Equal(reason == "disk" ? "export.io_failed" : Error.Cancelled.Code, result.Error!.Code);
        Assert.Equal("old", await File.ReadAllTextAsync(FilePath, Ct));
        Assert.Single(Directory.GetFiles(_folder));
        Assert.Equal(0, lifetime.Active);
    }

    private sealed class CollectingWriterFactory : IExportWriterFactory
    {
        public ExportOptions? LastOptions { get; private set; }

        public long? Capacity { get; set; }

        /// <summary>Runs before each row is written, with its number (from 1).</summary>
        public Action<int>? OnRow { get; set; }

        public Result<IExportWriter> Create(Stream output, ExportFormat format, ExportOptions options, ISqlLiteralFormatter literals)
        {
            LastOptions = options;
            return Result<IExportWriter>.Success(new CollectingWriter(output, Capacity, OnRow));
        }
    }

    private sealed class CollectingWriter(Stream output, long? capacity, Action<int>? onRow) : IExportWriter
    {
        public long? RowCapacity => capacity;

        private readonly List<string> _lines = [];

        public IReadOnlyList<ExportWarningDto> Warnings => [];

        public Task BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken)
        {
            _lines.Add(string.Join(',', columns.Select(c => c.Name)));
            return Task.CompletedTask;
        }

        public Task WriteRowAsync(object?[] row, CancellationToken cancellationToken)
        {
            onRow?.Invoke(_lines.Count);
            _lines.Add(string.Join(',', row.Select(v => v?.ToString())));
            return Task.CompletedTask;
        }

        public async Task CompleteAsync(CancellationToken cancellationToken) =>
            await output.WriteAsync(System.Text.Encoding.UTF8.GetBytes(string.Join('|', _lines)), cancellationToken);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
