using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Ai;

/// <summary>Receives the answer as it arrives.</summary>
public interface IAiTextSink
{
    /// <summary>Adds a piece of the answer.</summary>
    void Append(string text);
}

/// <summary>Where and with what a provider is called.</summary>
/// <param name="Endpoint">Base address.</param>
/// <param name="ApiKey">Key, only for this call; null when the provider takes none.</param>
public sealed record AiEndpoint(Uri Endpoint, string? ApiKey)
{
    /// <summary>Never writes the key.</summary>
    public override string ToString() => Endpoint.GetLeftPart(UriPartial.Authority);
}

/// <summary>One request. The messages are sent as they are; the adapter adds only the envelope of the protocol.</summary>
/// <param name="Endpoint">Where.</param>
/// <param name="Model">Model name.</param>
/// <param name="Messages">Messages.</param>
public sealed record AiChatRequest(AiEndpoint Endpoint, string Model, IReadOnlyList<AiMessage> Messages);

/// <summary>
/// Talks to one kind of AI server (ADR-MDA-048). It only exchanges text: it has no access to sessions, connections or
/// anything that runs a command.
/// </summary>
public interface IAiProvider
{
    /// <summary>The kind, one of <see cref="AiProviderKinds"/>.</summary>
    string Kind { get; }

    /// <summary>Lists the models the server offers; also the connection test.</summary>
    Task<Result<IReadOnlyList<string>>> ListModelsAsync(AiEndpoint endpoint, CancellationToken cancellationToken);

    /// <summary>Sends a conversation and streams the answer into <paramref name="sink"/>.</summary>
    Task<Result<AiCompletion>> CompleteAsync(AiChatRequest request, IAiTextSink? sink, CancellationToken cancellationToken);
}

/// <summary>The providers built into the application; there are no plug-ins.</summary>
public interface IAiProviderRegistry
{
    /// <summary>Kinds available.</summary>
    IReadOnlyList<string> Kinds { get; }

    /// <summary>The provider of a kind, or null.</summary>
    IAiProvider? Find(string kind);
}
