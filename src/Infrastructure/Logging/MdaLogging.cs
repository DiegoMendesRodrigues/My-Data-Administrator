using MyDataAdministrator.Security;
using Serilog;
using Serilog.Events;

namespace MyDataAdministrator.Infrastructure.Logging;

/// <summary>
/// Serilog configuration shared by the desktop host (EAS §14.1): structured local files, no
/// secrets, no SQL text from the local database.
/// </summary>
public static class MdaLogging
{
    /// <summary>File name pattern of the rolling log files.</summary>
    public const string FileName = "mda-.log";

    /// <summary>Configures sinks, levels and redaction.</summary>
    /// <param name="configuration">Configuration to fill.</param>
    /// <param name="logDirectory">Directory of the log files.</param>
    /// <param name="redactor">Redactor applied to every string property.</param>
    public static LoggerConfiguration Configure(
        this LoggerConfiguration configuration,
        string logDirectory,
        ISensitiveDataRedactor redactor)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);
        ArgumentNullException.ThrowIfNull(redactor);

        return configuration
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
            // EF Core logs command text at Information; keep local SQL out of the logs.
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.With(new RedactingEnricher(redactor))
            .WriteTo.File(
                Path.Combine(logDirectory, FileName),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                formatProvider: System.Globalization.CultureInfo.InvariantCulture,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{" + RedactingEnricher.ExceptionProperty + "}");
    }
}
