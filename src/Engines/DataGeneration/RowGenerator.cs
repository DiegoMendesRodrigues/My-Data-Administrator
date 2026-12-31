using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Bogus;
using Bogus.DataSets;
using MyDataAdministrator.Application.Abstractions.Generation;
using MyDataAdministrator.Application.Contracts.Generation;

namespace MyDataAdministrator.Engines.DataGeneration;

/// <summary>Creates the row generators.</summary>
internal sealed class RowGeneratorFactory : IRowGeneratorFactory
{
    public IRowGenerator Create(RowRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        return new RowGenerator(recipe);
    }
}

/// <summary>
/// Writes the rows of one table. Each column and each reference has its own random sequence, seeded from the seed, the table and
/// the name, so that changing one column leaves the others as they were. Values that may not repeat carry the row number, so that
/// nothing about the rows already written is kept in memory, except the keys that may not repeat together.
/// </summary>
internal sealed class RowGenerator : IRowGenerator
{
    private const string Locale = "pt_BR";

    private readonly RowRecipe _recipe;
    private readonly Faker[] _fakers;
    private readonly ValueKind[] _kinds;
    private readonly string[][] _lists;
    private readonly Randomizer[] _references;
    private readonly IReadOnlyList<IReadOnlyList<object?>>?[] _keys;
    private readonly bool[] _empty;
    private readonly List<IReadOnlyList<object?>> _selfKeys = [];
    private readonly HashSet<string> _combined = new(StringComparer.Ordinal);
    private int _selfReference = -1;
    private IReadOnlyList<int> _selfColumns = [];
    private long _row;
    private ulong _combination;
    private ulong _step;
    private ulong _start;

    public RowGenerator(RowRecipe recipe)
    {
        _recipe = recipe;
        _fakers = new Faker[recipe.Columns.Count];
        _kinds = new ValueKind[recipe.Columns.Count];
        _lists = new string[recipe.Columns.Count][];
        for (var i = 0; i < _fakers.Length; i++)
        {
            var column = recipe.Columns[i];
            _kinds[i] = ColumnShapes.KindOf(recipe.Dialect, column.Column);
            _lists[i] = column.Generator == GeneratorIds.List ? ListOf(column) : [];
            if (column.Generator is not null)
            {
                _fakers[i] = new Faker(Locale) { Random = new Randomizer(SeedOf(column.Column.Name)) };
            }
        }

        _references = [.. recipe.References.Select((_, i) => new Randomizer(SeedOf("reference " + i.ToString(CultureInfo.InvariantCulture))))];
        _keys = new IReadOnlyList<IReadOnlyList<object?>>?[recipe.References.Count];
        _empty = new bool[recipe.References.Count];
    }

    public void SetKeys(int reference, IReadOnlyList<IReadOnlyList<object?>>? keys)
    {
        _keys[reference] = keys;
        _combination = 0;
        _step = 0;
    }

    public void SetEmpty(int reference, bool empty) => _empty[reference] = empty;

    public void SelfReference(int reference, IReadOnlyList<int> referencedColumns)
    {
        _selfReference = reference;
        _selfColumns = referencedColumns;
    }

    private static string CombinationOf(IReadOnlyList<object?> values)
    {
        return string.Join('\u001f', values.Select(v => v switch
        {
            byte[] bytes => Convert.ToHexString(bytes),
            decimal d => d.ToString("0.############################", CultureInfo.InvariantCulture),
            _ => Convert.ToString(v, CultureInfo.InvariantCulture),
        }));
    }

    public object?[]? Next()
    {
        var row = new object?[_recipe.Columns.Count];
        // The e-mails come last: they are written from the name of the same row.
        for (var i = 0; i < row.Length; i++)
        {
            if (_recipe.Columns[i].Generator is not (null or GeneratorIds.Email))
            {
                row[i] = Value(i);
            }
        }

        for (var i = 0; i < row.Length; i++)
        {
            if (_recipe.Columns[i].Generator == GeneratorIds.Email)
            {
                row[i] = Value(i, row);
            }
        }

        if (_recipe.Combination.Count > 0 && !Combine(row))
        {
            return null;
        }

        for (var r = 0; r < _recipe.References.Count; r++)
        {
            if (!_recipe.Combination.Contains(r))
            {
                Refer(row, r);
            }
        }

        if (_selfReference >= 0 && _selfKeys.Count < GenerationLimits.MaxReferenceKeys)
        {
            _selfKeys.Add([.. _selfColumns.Select(c => row[c])]);
        }

        _row++;
        return row;
    }

    private void Refer(object?[] row, int index)
    {
        var reference = _recipe.References[index];
        var random = _references[index];
        var nullPercent = _recipe.Columns[reference.Columns[0]].NullPercent;
        var drawNull = nullPercent > 0 && random.Int(0, 99) < nullPercent;
        if (index == _selfReference)
        {
            // The first row points at itself; the others at a row already written.
            var key = _row == 0 ? [.. _selfColumns.Select(c => row[c])] : _selfKeys[random.Int(0, _selfKeys.Count - 1)];
            Assign(row, reference, key);
            return;
        }

        var keys = _keys[index];
        if (_empty[index] || drawNull || keys is { Count: 0 })
        {
            foreach (var column in reference.Columns)
            {
                row[column] = null;
            }

            return;
        }

        if (keys is null)
        {
            foreach (var column in reference.Columns)
            {
                row[column] = reference.Placeholder;
            }

            return;
        }

        Assign(row, reference, keys[random.Int(0, keys.Count - 1)]);
    }

    private static void Assign(object?[] row, GeneratedReference reference, IReadOnlyList<object?> key)
    {
        for (var i = 0; i < reference.Columns.Count; i++)
        {
            row[reference.Columns[i]] = key[i];
        }
    }

    // Walks the combinations of the keys in an order drawn from the seed, without repeating one and without keeping them.
    private bool Combine(object?[] row)
    {
        if (_recipe.Combination.Any(r => _keys[r] is null))
        {
            foreach (var r in _recipe.Combination)
            {
                Refer(row, r);
            }

            return true;
        }

        ulong size = 1;
        foreach (var r in _recipe.Combination)
        {
            var count = (ulong)_keys[r]!.Count;
            size = count == 0 ? 0 : size > ulong.MaxValue / count ? ulong.MaxValue : size * count;
        }

        if (size == 0)
        {
            return false;
        }

        if (_step == 0)
        {
            var random = new Randomizer(SeedOf("combination"));
            _start = (ulong)random.Long(0, long.MaxValue) % size;
            _step = ((ulong)random.Long(1, long.MaxValue) % size) | 1;
            while (BigInteger.GreatestCommonDivisor(_step, size) != BigInteger.One)
            {
                _step++;
            }
        }

        while (_combination < size)
        {
            var index = (ulong)(((UInt128)_step * _combination + _start) % size);
            _combination++;
            var values = new List<object?>();
            foreach (var r in _recipe.Combination)
            {
                var keys = _keys[r]!;
                Assign(row, _recipe.References[r], keys[(int)(index % (ulong)keys.Count)]);
                index /= (ulong)keys.Count;
                values.AddRange(_recipe.References[r].Columns.Select(c => row[c]));
            }

            // A table written in rounds starts the walk again: what an earlier round took is not taken twice.
            var combination = CombinationOf(values);
            if (!_recipe.UsedCombinations.Contains(combination) && _combined.Add(combination))
            {
                return true;
            }
        }

        return false;
    }

    private int SeedOf(string name)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"{_recipe.Seed}\u001f{_recipe.Table}\u001f{name}")));
        return (hash[0] | (hash[1] << 8) | (hash[2] << 16) | (hash[3] << 24)) & int.MaxValue;
    }

    private object? Value(int index, object?[]? row = null)
    {
        var column = _recipe.Columns[index];
        var faker = _fakers[index];
        var nullPercent = column.NullPercent;
        if (nullPercent > 0 && column.Column.IsNullable && faker.Random.Int(0, 99) < nullPercent)
        {
            return null;
        }

        var kind = _kinds[index];
        var number = column.FirstNumber + _row;
        switch (column.Generator)
        {
            case GeneratorIds.Sequence when kind == ValueKind.Text:
                return Fit(number.ToString(CultureInfo.InvariantCulture), column, number);
            case GeneratorIds.Sequence:
                return Number(kind, number);
            case GeneratorIds.Integer or GeneratorIds.Decimal when column.Unique:
                return Number(kind, number);
            case GeneratorIds.Integer:
                return kind == ValueKind.Year
                    ? faker.Random.Int(1970, 2025)
                    : Number(kind, faker.Random.Long(1, Math.Max(1, Math.Min(10_000, ColumnShapes.MaxInteger(_recipe.Dialect, column.Column)))));
            case GeneratorIds.Decimal:
                return Fraction(faker, column, kind);
            case GeneratorIds.Boolean:
                var flag = column.Unique ? number % 2 == 0 : faker.Random.Bool();
                return flag;
            case GeneratorIds.Date:
                var day = GenerationLimits.ReferenceDate.AddDays(-(column.Unique ? number : faker.Random.Int(0, 3650)));
                return _recipe.Dialect is "oracle" or "firebird" or "db2" ? day.Date : DateOnly.FromDateTime(day);
            case GeneratorIds.DateTime:
                var moment = GenerationLimits.ReferenceDate.AddSeconds(-(column.Unique ? number : faker.Random.Int(0, 3650 * 86_400)));
                return kind == ValueKind.DateTimeOffset ? new DateTimeOffset(moment, TimeSpan.Zero) : moment;
            case GeneratorIds.Time:
                var span = TimeSpan.FromSeconds(column.Unique ? number % 86_400 : faker.Random.Int(0, 86_399));
                return _recipe.Dialect is "postgresql" or "sqlite" or "duckdb" ? TimeOnly.FromTimeSpan(span) : span;
            case GeneratorIds.Uuid:
                var bytes = faker.Random.Bytes(16);
                bytes[7] = (byte)((bytes[7] & 0x0F) | 0x40);
                bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
                var id = new Guid(bytes);
                return kind == ValueKind.Guid && _recipe.Dialect is not ("oracle" or "firebird" or "db2") ? id : Cut(id.ToString("D"), column);
            case GeneratorIds.Binary:
                return faker.Random.Bytes(Math.Min(16, column.Column.Length is > 0 ? column.Column.Length.Value : 16));
            case GeneratorIds.Json:
                return "{\"id\": " + number.ToString(CultureInfo.InvariantCulture) + "}";
            case GeneratorIds.List:
                return FromList(faker, column, _lists[index], kind, number);
            default:
                return Words(faker, column, number, row);
        }
    }

    private static object Number(ValueKind kind, long number) => kind switch
    {
        ValueKind.Decimal => (decimal)number,
        ValueKind.Double => (double)number,
        ValueKind.Boolean => number % 2 == 0,
        _ => number,
    };

    private object Fraction(Faker faker, GeneratedColumn column, ValueKind kind)
    {
        if (kind == ValueKind.Double)
        {
            return Math.Round(faker.Random.Double(0, 10_000), 2);
        }

        var scale = Math.Clamp(column.Column.Scale ?? 2, 0, 10);
        var digits = column.Column.Precision is { } precision ? Math.Clamp(precision - scale, 0, 4) : 4;
        var max = (decimal)Math.Pow(10, digits);
        var value = Math.Round(faker.Random.Decimal(0, max), Math.Min(scale, 2), MidpointRounding.ToZero);
        return Math.Min(value, max - (digits == 0 ? 1 : 0.01m));
    }

    private static string[] ListOf(GeneratedColumn column) =>
        column.Argument is { Length: > 0 } argument
            ? argument.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [.. ColumnShapes.EnumValues(column.Column.NativeType)];

    private static object? FromList(Faker faker, GeneratedColumn column, string[] values, ValueKind kind, long number)
    {
        if (values.Length == 0)
        {
            return null;
        }

        var value = column.Unique ? values[(int)((number - 1) % values.Length)] : values[faker.Random.Int(0, values.Length - 1)];
        return kind switch
        {
            ValueKind.Integer when long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l) => l,
            ValueKind.Decimal when decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
            ValueKind.Double when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) => f,

            // A value that is not a number is sent as written: the server refuses it and the group is undone.
            _ => value,
        };
    }

    private string Words(Faker faker, GeneratedColumn column, long number, object?[]? row)
    {
        if (column.Generator == GeneratorIds.Email)
        {
            var local = NameInRow(row) ?? Slug(faker.Name.FirstName()) + "." + Slug(faker.Name.LastName());
            if (column.Unique)
            {
                local += "." + number.ToString(CultureInfo.InvariantCulture);
            }

            var length = ColumnShapes.MaxLength(column.Column);
            const string Domain = "@example.com";
            if (local.Length + Domain.Length <= length)
            {
                return local + Domain;
            }

            // A short column keeps the domain and the number, which is what makes the address safe and unique.
            var suffix = column.Unique ? Base36(number) : string.Empty;
            var room = length - Domain.Length - suffix.Length;
            return room < 0 ? Cut(suffix + Domain, column) : local[..Math.Min(local.Length, room)] + suffix + Domain;
        }

        if (column.Generator is GeneratorIds.Cpf or GeneratorIds.Cnpj)
        {
            var digits = column.Generator == GeneratorIds.Cpf ? 9 : 12;
            var root = column.Unique ? number : faker.Random.Long(1, (long)Math.Pow(10, digits) - 1);
            var text = Invalid(root.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0')[..digits], column.Generator == GeneratorIds.Cnpj);
            return Fit(text, column, number);
        }

        var value = column.Generator switch
        {
            GeneratorIds.Name => faker.Name.FullName(),
            GeneratorIds.FirstName => faker.Name.FirstName(),
            GeneratorIds.LastName => faker.Name.LastName(),
            GeneratorIds.Phone => faker.Phone.PhoneNumber("(##) 9####-####"),
            GeneratorIds.Company => faker.Company.CompanyName(),
            GeneratorIds.City => faker.Address.City(),
            GeneratorIds.State => faker.Address.StateAbbr(),
            GeneratorIds.Country => faker.Address.Country(),
            GeneratorIds.Address => faker.Address.StreetAddress(),
            GeneratorIds.ZipCode => faker.Random.ReplaceNumbers("#####-###"),
            _ => new Lorem(Locale) { Random = faker.Random }.Sentence(faker.Random.Int(2, 6)),
        };
        return Fit(value, column, number);
    }

    // The value within the length of the column; a unique one ends with the row number.
    private static string Fit(string value, GeneratedColumn column, long number)
    {
        if (!column.Unique)
        {
            return Cut(value, column);
        }

        var length = ColumnShapes.MaxLength(column.Column);
        var suffix = " " + number.ToString(CultureInfo.InvariantCulture);
        if (suffix.Length < length)
        {
            return value[..Math.Min(value.Length, length - suffix.Length)] + suffix;
        }

        var compact = Base36(number);
        return compact.Length <= length ? compact : compact[^length..];
    }

    private static string Cut(string value, GeneratedColumn column)
    {
        var length = ColumnShapes.MaxLength(column.Column);
        return value.Length <= length ? value : value[..length].TrimEnd();
    }

    private static string Base36(long number)
    {
        const string Digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        var text = new StringBuilder();
        do
        {
            text.Insert(0, Digits[(int)(number % 36)]);
            number /= 36;
        }
        while (number > 0);

        return text.ToString();
    }

    // "first.last" of the person of the row: from the columns of first and last name, or from the first column of full name.
    private string? NameInRow(object?[]? row)
    {
        if (row is null)
        {
            return null;
        }

        var parts = new[] { Of(GeneratorIds.FirstName), Of(GeneratorIds.LastName) }.OfType<string>().Select(Slug).ToList();
        if (parts.Count > 0)
        {
            return string.Join('.', parts);
        }

        // The number that ends a name that may not repeat is not part of it.
        var words = Of(GeneratorIds.Name)?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Any(char.IsLetter)).ToList();
        return words switch
        {
            null or { Count: 0 } => null,
            { Count: 1 } => Slug(words[0]),
            _ => Slug(string.Concat(words.Take(words.Count - 1))) + "." + Slug(words[^1]),
        };

        string? Of(string generator)
        {
            for (var i = 0; i < _recipe.Columns.Count; i++)
            {
                if (_recipe.Columns[i].Generator == generator && row[i] is string value && value.Any(char.IsLetter))
                {
                    return value;
                }
            }

            return null;
        }
    }

    private static string Slug(string name)
    {
        var text = new StringBuilder();
        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetter(c))
            {
                text.Append(char.ToLowerInvariant(c));
            }
        }

        return text.Length == 0 ? "user" : text.ToString();
    }

    /// <summary>A CPF (9 digits of root) or CNPJ (12) whose second check digit is wrong on purpose, formatted.</summary>
    internal static string Invalid(string root, bool cnpj)
    {
        var digits = root.Select(c => c - '0').ToList();
        for (var pass = 0; pass < 2; pass++)
        {
            var sum = 0;
            var weight = 2;
            for (var i = digits.Count - 1; i >= 0; i--)
            {
                sum += digits[i] * weight;
                weight = cnpj && weight == 9 ? 2 : weight + 1;
            }

            var check = sum % 11 < 2 ? 0 : 11 - (sum % 11);
            digits.Add(pass == 0 ? check : (check + 1) % 10);
        }

        var d = string.Concat(digits);
        return cnpj
            ? $"{d[..2]}.{d[2..5]}.{d[5..8]}/{d[8..12]}-{d[12..]}"
            : $"{d[..3]}.{d[3..6]}.{d[6..9]}-{d[9..]}";
    }
}
