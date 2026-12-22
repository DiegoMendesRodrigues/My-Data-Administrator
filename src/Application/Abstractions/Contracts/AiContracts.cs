namespace MyDataAdministrator.Application.Contracts.Ai;

/// <summary>The kinds of AI provider.</summary>
public static class AiProviderKinds
{
    /// <summary>Ollama on this computer.</summary>
    public const string Ollama = "ollama";

    /// <summary>A server on this computer that speaks the OpenAI API.</summary>
    public const string OpenAiLocal = "openai-local";
}

/// <summary>A configured provider. The API key is never returned.</summary>
/// <param name="Id">Id.</param>
/// <param name="Kind">One of <see cref="AiProviderKinds"/>.</param>
/// <param name="DisplayName">Name given by the user.</param>
/// <param name="Endpoint">Base address.</param>
/// <param name="Model">Chosen model.</param>
/// <param name="IsRemote">Whether what is sent leaves this computer.</param>
/// <param name="HasKey">Whether a key is stored.</param>
public sealed record AiProviderDto(Guid Id, string Kind, string DisplayName, string Endpoint, string Model, bool IsRemote, bool HasKey);

/// <summary>Creates or changes a provider.</summary>
/// <param name="Id">Null to create.</param>
/// <param name="Kind">One of <see cref="AiProviderKinds"/>.</param>
/// <param name="DisplayName">Name.</param>
/// <param name="Endpoint">Base address; ignored for cloud providers.</param>
/// <param name="Model">Model name.</param>
/// <param name="ApiKey">New key; null keeps the stored one, empty removes it.</param>
public sealed record SaveAiProviderRequest(Guid? Id, string Kind, string DisplayName, string Endpoint, string Model, string? ApiKey = null)
{
    /// <summary>Never writes the key.</summary>
    public override string ToString() => $"SaveAiProviderRequest {{ Id = {Id}, Kind = {Kind} }}";
}

/// <summary>A model as the interface describes it (EFT 5.14: manufacturer, access provider, model and capabilities are separate).</summary>
/// <param name="Manufacturer">Who made the model.</param>
/// <param name="AccessProvider">Who serves it.</param>
/// <param name="Model">Model name sent to the server.</param>
/// <param name="Endpoint">Where it is served.</param>
/// <param name="Modalities">Input and output kinds.</param>
/// <param name="Capabilities">What it is used for.</param>
public sealed record AiModelDescriptor(
    string Manufacturer, string AccessProvider, string Model, string Endpoint, IReadOnlyList<string> Modalities, IReadOnlyList<string> Capabilities);

/// <summary>AI preferences. Off unless the user turns it on (RF-MDA-062).</summary>
/// <param name="Enabled">Whether any AI function works.</param>
/// <param name="MaskNames">Whether object names are replaced before sending.</param>
/// <param name="MaxContextCharacters">Limit of the context sent.</param>
public sealed record AiSettingsDto(bool Enabled, bool MaskNames, int MaxContextCharacters)
{
    /// <summary>AI off, names sent, 24,000 characters.</summary>
    public static AiSettingsDto Default { get; } = new(false, false, 24_000);
}

/// <summary>Who wrote a message.</summary>
public static class AiRoles
{
    /// <summary>Instructions of the application.</summary>
    public const string System = "system";

    /// <summary>The user.</summary>
    public const string User = "user";

    /// <summary>The model.</summary>
    public const string Assistant = "assistant";
}

/// <summary>One message of a conversation.</summary>
/// <param name="Role">One of <see cref="AiRoles"/>.</param>
/// <param name="Text">Text.</param>
public sealed record AiMessage(string Role, string Text);

/// <summary>The answer of a model. It is text to be reviewed; nothing in it is executed.</summary>
/// <param name="Text">The text.</param>
/// <param name="InputTokens">Tokens read, when the server says.</param>
/// <param name="OutputTokens">Tokens written, when the server says.</param>
public sealed record AiCompletion(string Text, int? InputTokens, int? OutputTokens);
