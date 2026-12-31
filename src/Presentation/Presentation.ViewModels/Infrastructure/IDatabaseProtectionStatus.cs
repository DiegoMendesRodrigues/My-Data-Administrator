namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>Whether the local database is kept without encryption (ADR-MDA-053).</summary>
public interface IDatabaseProtectionStatus
{
    /// <summary>True when the database could not be encrypted, for lack of a secret store.</summary>
    bool IsUnprotected { get; }
}
