using MyDataAdministrator.Application.Abstractions.Generation;
using MyDataAdministrator.Application.Contracts.Generation;
using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Engines.DataGeneration;

/// <summary>The generators of each kind of column, and the proposal by the name of the column (ADR-MDA-077).</summary>
internal sealed class ValueGeneratorCatalog : IValueGeneratorCatalog
{
    private static readonly string[] Texts =
    [
        GeneratorIds.Text, GeneratorIds.Name, GeneratorIds.FirstName, GeneratorIds.LastName, GeneratorIds.Email, GeneratorIds.Phone,
        GeneratorIds.Cpf, GeneratorIds.Cnpj, GeneratorIds.Company, GeneratorIds.City, GeneratorIds.State, GeneratorIds.Country,
        GeneratorIds.Address, GeneratorIds.ZipCode, GeneratorIds.Uuid, GeneratorIds.List, GeneratorIds.Sequence,
    ];

    // Parts of a column name, Portuguese and English, in the order they are tried.
    private static readonly (string Generator, string[] Words)[] ByName =
    [
        (GeneratorIds.Email, ["email", "e_mail"]),
        (GeneratorIds.Cpf, ["cpf"]),
        (GeneratorIds.Cnpj, ["cnpj"]),
        (GeneratorIds.Phone, ["phone", "telefone", "celular", "fone"]),
        (GeneratorIds.ZipCode, ["zip", "cep", "postal"]),
        (GeneratorIds.FirstName, ["first_name", "firstname", "primeiro_nome"]),
        (GeneratorIds.LastName, ["last_name", "lastname", "sobrenome", "surname"]),
        (GeneratorIds.Company, ["company", "empresa", "razao_social", "razaosocial"]),
        (GeneratorIds.City, ["city", "cidade", "municipio"]),
        (GeneratorIds.State, ["state", "estado", "uf"]),
        (GeneratorIds.Country, ["country", "pais"]),
        (GeneratorIds.Address, ["address", "endereco", "logradouro", "street", "rua"]),
        (GeneratorIds.Name, ["name", "nome"]),
        (GeneratorIds.Uuid, ["uuid", "guid"]),
    ];

    public IReadOnlyList<string> GeneratorsFor(string dialect, SchemaColumn column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return ColumnShapes.KindOf(dialect, column) switch
        {
            ValueKind.Text => Texts,
            ValueKind.Integer => [GeneratorIds.Integer, GeneratorIds.Sequence, GeneratorIds.List],
            ValueKind.Decimal or ValueKind.Double => [GeneratorIds.Decimal, GeneratorIds.Integer, GeneratorIds.Sequence, GeneratorIds.List],
            ValueKind.Year => [GeneratorIds.Integer],
            ValueKind.Boolean => [GeneratorIds.Boolean],
            ValueKind.Date => [GeneratorIds.Date],
            ValueKind.DateTime or ValueKind.DateTimeOffset => [GeneratorIds.DateTime],
            ValueKind.Time => [GeneratorIds.Time],
            ValueKind.Guid => [GeneratorIds.Uuid],
            ValueKind.Binary => [GeneratorIds.Binary],
            ValueKind.Json => [GeneratorIds.Json],
            ValueKind.Enum => [GeneratorIds.List],
            _ => [],
        };
    }

    public string? Suggest(string dialect, SchemaColumn column)
    {
        var fitting = GeneratorsFor(dialect, column);
        if (fitting.Count == 0)
        {
            return null;
        }

        if (ColumnShapes.KindOf(dialect, column) != ValueKind.Text)
        {
            return fitting[0];
        }

        var name = column.Name.ToLowerInvariant();
        var words = name.Split('_', ' ');
        foreach (var (generator, parts) in ByName)
        {
            // Short words ("uf", "rua") only count as a whole word of the name.
            if (parts.Any(p => p.Length <= 4 && !p.Contains('_', StringComparison.Ordinal) && p is not ("nome" or "name" or "cpf" or "cnpj")
                    ? words.Contains(p)
                    : name.Contains(p, StringComparison.Ordinal)))
            {
                return generator;
            }
        }

        return GeneratorIds.Text;
    }
}
