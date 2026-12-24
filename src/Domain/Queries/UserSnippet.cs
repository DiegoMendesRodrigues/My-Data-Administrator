namespace MyDataAdministrator.Domain.Queries;

/// <summary>A code template written by the user. It is text only: the application never runs it by itself.</summary>
/// <param name="Id">Identifier; <see cref="Guid.Empty"/> for one not saved yet.</param>
/// <param name="Abbreviation">What is typed before Tab.</param>
/// <param name="Description">What it writes.</param>
/// <param name="Body">The command; <c>${name}</c> is a field and <c>${cursor}</c> is where the caret ends.</param>
/// <param name="Dialect">SQL dialect it belongs to, or <c>null</c> for all.</param>
/// <param name="Enabled">Whether the editor offers it.</param>
public sealed record UserSnippet(Guid Id, string Abbreviation, string Description, string Body, string? Dialect, bool Enabled);
