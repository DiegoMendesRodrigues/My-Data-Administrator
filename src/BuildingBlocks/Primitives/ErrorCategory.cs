namespace MyDataAdministrator.BuildingBlocks;

/// <summary>
/// Common error classification shared by every layer and connector (EAS §14.2).
/// </summary>
public enum ErrorCategory
{
    /// <summary>Input rejected before any external call.</summary>
    Validation,

    /// <summary>The server or identity provider rejected the credentials.</summary>
    Authentication,

    /// <summary>The caller is authenticated but not allowed to perform the operation.</summary>
    Authorization,

    /// <summary>The server could not be reached or the connection dropped.</summary>
    Network,

    /// <summary>The operation exceeded its time limit.</summary>
    Timeout,

    /// <summary>The database or driver reported an error not covered by a more specific category.</summary>
    Provider,

    /// <summary>The command text is not valid for the target dialect.</summary>
    Syntax,

    /// <summary>A constraint or integrity rule was violated.</summary>
    Constraint,

    /// <summary>The operation was cancelled by the user or by shutdown.</summary>
    Cancellation,

    /// <summary>A value could not be converted between provider and application types.</summary>
    Conversion,

    /// <summary>Local persistence (profiles, history, preferences) failed.</summary>
    LocalStorage,

    /// <summary>A required external component (driver, OS secret store, tool) is missing or failed.</summary>
    Dependency,

    /// <summary>The connector or server does not support the requested capability.</summary>
    UnsupportedCapability,

    /// <summary>The requested item does not exist.</summary>
    NotFound,

    /// <summary>The operation conflicts with the current state.</summary>
    Conflict,

    /// <summary>Unexpected internal failure.</summary>
    Internal,
}
