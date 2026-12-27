using MyDataAdministrator.Infrastructure.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace MyDataAdministrator.UnitTests.Infrastructure;

public sealed class RedactionTests
{
    private readonly SensitiveDataRedactor _redactor = new();

    [Theory]
    [InlineData("failed with ghp_abcdefghij0123456789abcdefghij012345")]
    [InlineData("github_pat_abcdefghij0123456789_abcdefghij")]
    public void GitHubTokens_AreMasked(string text) => Assert.DoesNotContain("abcdefghij", _redactor.Redact(text), StringComparison.Ordinal);

    [Theory]
    [InlineData("call failed for sk-ant-api03-abcdefghijklmnopqrst")]
    [InlineData("x-api-key: abcdefghijklmnopqrstuvwxyz")]
    [InlineData("key sk-proj-abcdefghijklmnopqrstuvwx in text")]
    public void AiKeys_AreMasked(string text) => Assert.DoesNotContain("abcdefghij", _redactor.Redact(text), StringComparison.Ordinal);

    [Theory]
    [InlineData("Server=db;User Id=ana;Password=s3cr3t;Database=x", "Server=db;User Id=ana;Password=***;Database=x")]
    [InlineData("Host=db;PWD = 'p;w'", "Host=db;PWD = '***'")]
    [InlineData("token=abc123&x=1", "token=***&x=1")]
    [InlineData("api_key: \"k-1\"", "api_key: \"***\"")]
    [InlineData("password=\"unterminated", "password=\"***\"")]
    [InlineData("AccountKey=Zm9v;EndpointSuffix=core", "AccountKey=***;EndpointSuffix=core")]
    [InlineData("Authorization: Bearer eyJhbGci", "Authorization: Bearer ***")]
    [InlineData("postgres://ana:hunter2@db:5432/app", "postgres://ana:***@db:5432/app")]
    [InlineData("{\"user\":\"ana\",\"password\":\"hunter2\"}", "{\"user\":\"ana\",\"password\":\"***\"}")]
    [InlineData("DB_PASSWORD=hunter2 PGHOST=db", "DB_PASSWORD=*** PGHOST=db")]
    [InlineData("Password=\"ab\"\"cd;ef\";Database=x", "Password=\"***\";Database=x")]
    [InlineData("{\"token\": \"ab\\\"cd\"}", "{\"token\": \"***\"}")]
    [InlineData("redis://:hunter2@db:6379", "redis://:***@db:6379")]
    public void Redact_MasksKnownSecretShapes(string input, string expected) =>
        Assert.Equal(expected, _redactor.Redact(input));

    [Theory]
    [InlineData("SELECT * FROM users")]
    [InlineData("Server=db;User Id=ana;Database=x")]
    [InlineData("")]
    public void Redact_LeavesOtherTextUnchanged(string input) => Assert.Equal(input, _redactor.Redact(input));

    [Fact]
    public void Enricher_RedactsScalarAndNestedProperties()
    {
        var sink = new CollectingSink();
        using (var logger = new LoggerConfiguration()
            .Enrich.With(new RedactingEnricher(_redactor))
            .WriteTo.Sink(sink)
            .CreateLogger())
        {
            logger.Information(
                "Connecting with {ConnectionString} and {@Options} and {Items}",
                "Server=db;Password=p1",
                new { Endpoint = "db", Pwd = "Pwd=p2" },
                new[] { "token=p3", "plain" });
        }

        var rendered = sink.Events.Single().RenderMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.DoesNotContain("p1", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("p2", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("p3", rendered, StringComparison.Ordinal);
        Assert.Contains("plain", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void Configure_WritesRedactedFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mda-log-tests", Guid.NewGuid().ToString("N"));
        try
        {
            using (var logger = new LoggerConfiguration().Configure(directory, _redactor).CreateLogger())
            {
                logger.Information("Opening {Target}", "Data Source=x;Password=topsecret");
                logger.Error(new InvalidOperationException("Bad option in 'Server=y;Password=topsecret'"), "Failed");
            }

            var text = File.ReadAllText(Directory.GetFiles(directory, "mda-*.log").Single());
            Assert.Contains("Password=***", text, StringComparison.Ordinal);
            Assert.DoesNotContain("topsecret", text, StringComparison.Ordinal);
            Assert.Contains("System.InvalidOperationException: Bad option in 'Server=y;Password=***", text, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void ATextThatTakesTooLong_IsHiddenWhole()
    {
        // Every dot starts the search for an address again: far above the time limit of the expression.
        var text = string.Concat(Enumerable.Repeat("a.", 400_000)) + " password=topsecret";

        Assert.DoesNotContain("topsecret", _redactor.Redact(text), StringComparison.Ordinal);
    }

    private sealed class CollectingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
