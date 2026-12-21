using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>The connector is read-only by construction (ADR-MDA-035): the only text it sends is one <c>SELECT</c>.</summary>
internal static class CqlGuard
{
    /// <summary>Whether the text is exactly one SELECT statement (a trailing semicolon is allowed).</summary>
    public static bool IsSingleSelect(string text) => SingleReadGuard.IsSingleRead(text, "SELECT");
}
