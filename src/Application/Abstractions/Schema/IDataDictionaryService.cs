using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Application.Abstractions.Schema;

/// <summary>Headings of the dictionary, in the user's language.</summary>
public sealed record DictionaryLabels(
    string Title, string Column, string Type, string Required, string Default, string Keys, string ForeignKeys, string Indexes,
    string Checks, string Unique, string PrimaryKey, string Identity, string Yes, string No, string Warnings);

/// <summary>Writes a data dictionary from a schema snapshot, without any AI (ADR-MDA-052).</summary>
public interface IDataDictionaryService
{
    /// <summary>The dictionary as Markdown.</summary>
    string ToMarkdown(SchemaSnapshot snapshot, DictionaryLabels labels);

    /// <summary>The dictionary as a standalone HTML page; every name is escaped.</summary>
    string ToHtml(SchemaSnapshot snapshot, DictionaryLabels labels);
}
