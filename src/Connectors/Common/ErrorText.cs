namespace MyDataAdministrator.Connectors.Common;

/// <summary>Text of a server or driver inside an error message.</summary>
public static class ErrorText
{
    private const int MaxLength = 300;

    /// <summary>At most 300 characters of <paramref name="text"/>, or "no details" when there is none.</summary>
    public static string Limit(string? text) =>
        string.IsNullOrWhiteSpace(text) ? "no details" : text.Length > MaxLength ? text[..MaxLength] : text;
}
