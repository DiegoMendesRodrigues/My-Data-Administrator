namespace MyDataAdministrator.Application.Contracts.Ai;

/// <summary>The kinds of AI provider.</summary>
public static class AiProviderKinds
{
    /// <summary>Ollama on this computer.</summary>
    public const string Ollama = "ollama";

    /// <summary>A server on this computer that speaks the OpenAI API.</summary>
    public const string OpenAiLocal = "openai-local";

    /// <summary>Anthropic API (remote).</summary>
    public const string Anthropic = "anthropic";

    /// <summary>OpenAI API (remote).</summary>
    public const string OpenAi = "openai";

    /// <summary>DeepSeek API (remote).</summary>
    public const string DeepSeek = "deepseek";

    /// <summary>Google Gemini API, through its OpenAI-compatible address (remote).</summary>
    public const string Gemini = "gemini";

    /// <summary>Mistral API (remote).</summary>
    public const string Mistral = "mistral";

    /// <summary>Whether what is sent leaves this computer.</summary>
    public static bool IsRemote(string kind) => kind is Anthropic or OpenAi or DeepSeek or Gemini or Mistral;

    /// <summary>The fixed address of a remote kind (ADR-MDA-051 and 058), or the usual one of a local kind.</summary>
    public static string DefaultEndpoint(string kind) => kind switch
    {
        Anthropic => "https://api.anthropic.com/",
        OpenAi => "https://api.openai.com/",
        DeepSeek => "https://api.deepseek.com/",
        Gemini => "https://generativelanguage.googleapis.com/v1beta/openai/",
        Mistral => "https://api.mistral.ai/",
        Ollama => "http://localhost:11434",
        _ => "http://localhost:1234",
    };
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

/// <summary>What the assistant is asked to do.</summary>
public static class AiTasks
{
    /// <summary>Write SQL from a description.</summary>
    public const string Generate = "generate";

    /// <summary>Explain a statement.</summary>
    public const string Explain = "explain";

    /// <summary>Correct a statement.</summary>
    public const string Fix = "fix";

    /// <summary>Format a statement.</summary>
    public const string Format = "format";

    /// <summary>Suggest how to make a statement cheaper.</summary>
    public const string Advise = "advise-query";

    /// <summary>Review the structure of tables.</summary>
    public const string ReviewSchema = "review-schema";

    /// <summary>Read the server's health numbers; only aggregates are sent.</summary>
    public const string Diagnose = "diagnose-server";

    /// <summary>Describe tables and columns.</summary>
    public const string Document = "document";

    /// <summary>Convert a statement to another dialect. Nothing is applied.</summary>
    public const string Convert = "convert";
}

/// <summary>How much goes into the context. Rows of data are never part of it.</summary>
public enum AiContextLevel
{
    /// <summary>Only what the user typed.</summary>
    None,

    /// <summary>Structure of the chosen tables.</summary>
    Structure,

    /// <summary>Structure and the statement.</summary>
    StructureAndQuery,

    /// <summary>Structure, statement and its plan (which is not run).</summary>
    StructureAndPlan,
}

/// <summary>Asks for the preview of what would be sent.</summary>
/// <param name="ProviderId">Provider.</param>
/// <param name="Task">One of <see cref="AiTasks"/>.</param>
/// <param name="Instruction">What the user typed.</param>
/// <param name="ConnectorId">Connector, which gives the SQL dialect.</param>
/// <param name="Level">How much context.</param>
/// <param name="SessionId">Open session, to read structure and plan.</param>
/// <param name="Tables">Chosen tables, as <c>schema.name</c> or <c>name</c>; tables named in the statement are added.</param>
/// <param name="Query">The statement.</param>
/// <param name="TargetConnectorId"></param>
public sealed record AiContextRequest(
    Guid ProviderId, string Task, string Instruction, string ConnectorId, AiContextLevel Level,
    Guid? SessionId = null, IReadOnlyList<string>? Tables = null, string? Query = null, string? TargetConnectorId = null);

/// <summary>Exactly what would leave, to be approved. Sending needs the token and the same messages.</summary>
/// <param name="ProviderId">Provider.</param>
/// <param name="ProviderName">Its name.</param>
/// <param name="Host">Destination host.</param>
/// <param name="IsRemote">Whether it leaves this computer.</param>
/// <param name="NeedsConsent">Whether the provider still has to be authorized.</param>
/// <param name="Model">Model.</param>
/// <param name="Messages">The text, word for word.</param>
/// <param name="Characters">Size.</param>
/// <param name="EstimatedTokens">Rough estimate.</param>
/// <param name="MaskedValues">How many values and comments were replaced.</param>
/// <param name="NamesMasked">Whether names were replaced.</param>
/// <param name="Truncated">Whether tables were left out to respect the limit.</param>
/// <param name="Token">Single-use approval.</param>
/// <param name="Cost"></param>
public sealed record AiPreviewDto(
    Guid ProviderId, string ProviderName, string Host, bool IsRemote, bool NeedsConsent, string Model, IReadOnlyList<AiMessage> Messages,
    int Characters, int EstimatedTokens, int MaskedValues, bool NamesMasked, bool Truncated, string Token,
    AiCostEstimate? Cost = null);

/// <summary>A rough price from the catalog shipped with the application; not a bill.</summary>
/// <param name="InputUsd">Estimated cost of what is sent.</param>
/// <param name="OutputUsdPerMillion">Price of each million tokens of the answer.</param>
/// <param name="CatalogDate">When the prices were collected.</param>
public sealed record AiCostEstimate(decimal InputUsd, decimal OutputUsdPerMillion, DateOnly CatalogDate);

/// <summary>Sends what was approved.</summary>
/// <param name="ProviderId">Provider.</param>
/// <param name="Messages">The messages of the preview.</param>
/// <param name="Token">The token of the preview.</param>
public sealed record AiSendRequest(Guid ProviderId, IReadOnlyList<AiMessage> Messages, string Token);

/// <summary>The answer, with the masked values put back. It is text to review.</summary>
/// <param name="Text">Answer.</param>
/// <param name="Model">Model that answered.</param>
/// <param name="Blocks">SQL blocks found in the answer, each with its risk.</param>
public sealed record AiAnswerDto(string Text, string Model, IReadOnlyList<AiCodeBlockDto> Blocks);

/// <summary>A block of SQL the model suggested. It is only text.</summary>
/// <param name="Sql">The text.</param>
/// <param name="Risk">One of <see cref="AiRisks"/>.</param>
public sealed record AiCodeBlockDto(string Sql, string Risk);

/// <summary>How risky a suggested statement looks, by the same analysis as the editor's.</summary>
public static class AiRisks
{
    /// <summary>Only reads.</summary>
    public const string Read = "read";

    /// <summary>Changes data, structure or settings.</summary>
    public const string Changes = "changes";

    /// <summary>Removes data or objects.</summary>
    public const string Destructive = "destructive";

    /// <summary>Could not be classified.</summary>
    public const string Unknown = "unknown";
}
