namespace MyDataAdministrator.Application.Abstractions.Ai;

/// <summary>Says whether a local AI server is on this computer. Looks at this computer only.</summary>
public interface ILocalAiDetector
{
    /// <summary>
    /// Whether the program of the given kind is installed, or something answers at <paramref name="endpoint"/>.
    /// An address of another computer is never reached and counts as absent.
    /// </summary>
    Task<bool> IsAvailableAsync(string kind, Uri endpoint, CancellationToken cancellationToken);
}
