namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>Why a folder cannot become the data folder.</summary>
public enum DataFolderProblem
{
    /// <summary>It can be used.</summary>
    None,

    /// <summary>It is not a full path.</summary>
    NotAbsolute,

    /// <summary>It is inside the folder in use.</summary>
    InsideCurrent,

    /// <summary>It cannot be created or written to.</summary>
    NotWritable,
}

/// <summary>Result of choosing a data folder.</summary>
/// <param name="Problem">What prevents the change, if anything.</param>
/// <param name="HasDatabase">Whether the folder already has a database, which is then used as it is.</param>
public sealed record DataFolderResult(DataFolderProblem Problem, bool HasDatabase = false);

/// <summary>Where the local data lives (ADR-MDA-055); implemented by the composition root. A change applies at the next start.</summary>
public interface IDataLocationService
{
    /// <summary>The folder the application will use the next time it opens.</summary>
    string ConfiguredFolder { get; }

    /// <summary>Whether an environment variable sets the folder, which then cannot be changed.</summary>
    bool IsOverridden { get; }

    /// <summary>Checks the folder and, when it can be used, records it for the next start.</summary>
    DataFolderResult Change(string folder);
}
