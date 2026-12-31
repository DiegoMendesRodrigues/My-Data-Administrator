using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Application.Contracts.Comparison;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.Migration;

/// <summary>
/// The single normalizer and the hash comparison of rows (ADR-MDA-076): each value is written in one canonical form, whatever
/// the database that gave it, before being hashed. What has no safe equivalence is refused, never taken as equal.
/// </summary>
internal sealed partial class RowComparer : IRowComparer
{
    public bool IsComparable(RowColumnRule rule, string sourceConnector, string targetConnector)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return Column.From(rule, sourceConnector, targetConnector, new DataCompareOptions()).Category != Category.None;
    }

    public IRowComparison Create(
        IReadOnlyList<RowColumnRule> rules, string sourceConnector, string targetConnector, DataCompareOptions options, int capacity)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(options);
        return new Comparison([.. rules.Select(r => Column.From(r, sourceConnector, targetConnector, options))], options, capacity);
    }

    private enum Category
    {
        None,
        Number,
        Boolean,
        DateTime,
        Binary,
        Text,
        Guid,
        Json,
    }

    /// <summary>A column with its rules already worked out, so that nothing is decided per row.</summary>
    private sealed record Column(
        Category Category, bool IsKey, bool TrimEnd, bool EmptyIsNull, bool CheckPlaceholder, long CompareUnit, long TargetUnit)
    {
        public static Column From(RowColumnRule rule, string sourceConnector, string targetConnector, DataCompareOptions options)
        {
            var source = TypeName(rule.SourceType);
            var target = TypeName(rule.TargetType);
            var category = CategoryOf(
                KindOf(rule.SourceKind, source), KindOf(rule.TargetKind, target), source, target, sourceConnector, targetConnector);
            var fixedText = IsFixedText(source) || IsFixedText(target);
            var oracle = sourceConnector == "oracle" || targetConnector == "oracle";
            var declared = Math.Min(Digits(sourceConnector, rule.SourceType), Digits(targetConnector, rule.TargetType));
            var unit = Unit(declared);
            if (!rule.IsKey)
            {
                unit = Math.Max(unit, options.DatePrecision switch
                {
                    DatePrecision.Days => TimeSpan.TicksPerDay,
                    DatePrecision.Seconds => TimeSpan.TicksPerSecond,
                    DatePrecision.Milliseconds => TimeSpan.TicksPerMillisecond,
                    _ => TimeSpan.TicksPerMicrosecond,
                });
            }

            // Keys are compared exactly: the options never merge two rows into one.
            return new Column(
                category,
                rule.IsKey,
                fixedText || (!rule.IsKey && options.TrimTrailingSpaces),
                !rule.IsKey && (oracle || options.EmptyIsNull),
                rule.SourceKind != BrowseValueKind.Text || rule.TargetKind != BrowseValueKind.Text,
                unit,
                Unit(Digits(targetConnector, rule.TargetType)));
        }

        // Upper case, without schema and size: "nvarchar(10)" is "NVARCHAR".
        private static string TypeName(string? type)
        {
            var text = (type ?? string.Empty).ToUpperInvariant();
            var size = text.IndexOf('(', StringComparison.Ordinal);
            if (size >= 0)
            {
                var close = text.IndexOf(')', size);
                text = text[..size] + (close < 0 ? string.Empty : text[(close + 1)..]);
            }

            return text[(text.LastIndexOf('.') + 1)..].Trim(' ', '"');
        }

        private static BrowseValueKind KindOf(BrowseValueKind kind, string type) =>
            kind == BrowseValueKind.Other && type == "NUMBER" ? BrowseValueKind.Decimal : kind;

        private static bool IsFixedText(string type) => type is "CHAR" or "NCHAR" or "BPCHAR" or "CHARACTER";

        private static Category CategoryOf(
            BrowseValueKind a, BrowseValueKind b, string source, string target, string sourceConnector, string targetConnector)
        {
            // SQL Server's "timestamp" is a row version: it means nothing in another table.
            if (SpatialTypes.IsSpatial(source) || SpatialTypes.IsSpatial(target) || IsRowVersion(sourceConnector, source) || IsRowVersion(targetConnector, target))
            {
                return Category.None;
            }

            static bool Numeric(BrowseValueKind k) => k is BrowseValueKind.Integer or BrowseValueKind.Decimal;
            static bool Textual(BrowseValueKind k) => k is BrowseValueKind.Text or BrowseValueKind.Other;
            if (Numeric(a) && Numeric(b))
            {
                return Category.Number;
            }

            if ((a == BrowseValueKind.Boolean && (b == BrowseValueKind.Boolean || Numeric(b))) || (b == BrowseValueKind.Boolean && Numeric(a)))
            {
                return Category.Boolean;
            }

            if ((a == BrowseValueKind.DateTime && (b == BrowseValueKind.DateTime || Textual(b)))
                || (b == BrowseValueKind.DateTime && Textual(a)))
            {
                return Category.DateTime;
            }

            if (a == BrowseValueKind.Binary && b == BrowseValueKind.Binary)
            {
                return Category.Binary;
            }

            if (!Textual(a) || !Textual(b))
            {
                return Category.None;
            }

            if (source.Contains("UUID", StringComparison.Ordinal) || target.Contains("UUID", StringComparison.Ordinal)
                || source == "UNIQUEIDENTIFIER" || target == "UNIQUEIDENTIFIER")
            {
                return Category.Guid;
            }

            return source.StartsWith("JSON", StringComparison.Ordinal) || target.StartsWith("JSON", StringComparison.Ordinal)
                ? Category.Json
                : Category.Text;
        }

        private static bool IsRowVersion(string connector, string type) =>
            type == "ROWVERSION" || (type == "TIMESTAMP" && connector.Contains("sqlserver", StringComparison.Ordinal));

        // Fraction digits the column holds, out of the seven of a .NET tick.
        private static int Digits(string connector, string? type)
        {
            var text = (type ?? string.Empty).ToUpperInvariant();
            if (!text.Contains("TIME", StringComparison.Ordinal))
            {
                return 6;
            }

            var size = SizeOfType().Match(text);
            if (size.Success)
            {
                return Math.Min(6, int.Parse(size.Groups[1].ValueSpan, CultureInfo.InvariantCulture));
            }

            if (connector is "mysql" or "mariadb" || text == "SMALLDATETIME")
            {
                return 0;
            }

            // The old DATETIME of SQL Server keeps thirds of a hundredth: only hundredths survive a copy exactly.
            return text == "DATETIME" && connector.Contains("sqlserver", StringComparison.Ordinal) ? 2 : 6;
        }

        private static long Unit(int digits) => (long)Math.Pow(10, 7 - digits);
    }

    [GeneratedRegex(@"\((\d)\)", RegexOptions.CultureInvariant)]
    private static partial Regex SizeOfType();

    [GeneratedRegex(@"^-?\d{1,3}:\d\d", RegexOptions.CultureInvariant)]
    private static partial Regex TimeText();

    private sealed class Comparison(Column[] columns, DataCompareOptions options, int capacity) : IRowComparison
    {
        // The top bit of the value hash marks a matched row, so that a source row costs only its two hashes.
        private static readonly UInt128 Matched = UInt128.One << 127;

        private readonly Dictionary<UInt128, UInt128> _source = new(capacity);
        private readonly HashSet<UInt128> _targetOnly = [];
        private readonly ArrayBufferWriter<byte> _keys = new(256);
        private readonly ArrayBufferWriter<byte> _values = new(1024);
        private long _matched;

        public long OnlyInSource => _source.Count - _matched;

        public bool TryHash(IReadOnlyList<object?> row, bool fromSource, out RowHashes hashes, out int badColumn)
        {
            _keys.ResetWrittenCount();
            _values.ResetWrittenCount();
            for (var i = 0; i < columns.Length; i++)
            {
                if (!TryNormalize(columns[i], row[i], out var text))
                {
                    hashes = default;
                    badColumn = i;
                    return false;
                }

                Append(columns[i].IsKey ? _keys : _values, text);
            }

            badColumn = -1;
            hashes = new RowHashes(Hash(_keys.WrittenSpan), Hash(_values.WrittenSpan) & ~Matched);
            return true;
        }

        public bool AddSource(RowHashes hashes) => _source.TryAdd(hashes.Key, hashes.Values);

        public RowMatch AddTarget(RowHashes hashes, out UInt128 sourceValues)
        {
            ref var found = ref CollectionsMarshal.GetValueRefOrNullRef(_source, hashes.Key);
            if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref found))
            {
                sourceValues = default;
                return _targetOnly.Add(hashes.Key) ? RowMatch.OnlyTarget : RowMatch.DuplicateKey;
            }

            sourceValues = found & ~Matched;
            if ((found & Matched) != 0)
            {
                return RowMatch.DuplicateKey;
            }

            found |= Matched;
            _matched++;
            return sourceValues == hashes.Values ? RowMatch.Same : RowMatch.Different;
        }

        public bool IsOnlyInSource(UInt128 key) => _source.TryGetValue(key, out var values) && (values & Matched) == 0;

        public bool AreEqual(int column, object? source, object? target) =>
            TryNormalize(columns[column], source, out var a) && TryNormalize(columns[column], target, out var b)
            && string.Equals(a, b, StringComparison.Ordinal);

        public object? ForTarget(int column, object? value)
        {
            var unit = columns[column].TargetUnit;
            return value switch
            {
                DateTime date => new DateTime(date.Ticks - (date.Ticks % unit), date.Kind),
                DateTimeOffset date => new DateTimeOffset(date.Ticks - (date.Ticks % unit), date.Offset),
                TimeSpan time => TimeSpan.FromTicks(time.Ticks - (time.Ticks % unit)),
                TimeOnly time => new TimeOnly(time.Ticks - (time.Ticks % unit)),
                _ => value,
            };
        }

        private static void Append(ArrayBufferWriter<byte> buffer, string? text)
        {
            if (text is null)
            {
                buffer.GetSpan(1)[0] = 0;
                buffer.Advance(1);
                return;
            }

            var length = Encoding.UTF8.GetByteCount(text);
            var span = buffer.GetSpan(length + 5);
            span[0] = 1;
            BinaryPrimitives.WriteInt32LittleEndian(span[1..], length);
            Encoding.UTF8.GetBytes(text, span[5..]);
            buffer.Advance(length + 5);
        }

        private static UInt128 Hash(ReadOnlySpan<byte> data)
        {
            Span<byte> hash = stackalloc byte[32];
            SHA256.HashData(data, hash);
            return BinaryPrimitives.ReadUInt128LittleEndian(hash);
        }

        private bool TryNormalize(Column column, object? value, out string? text)
        {
            text = null;
            if (value is null or DBNull)
            {
                return true;
            }

            if (column.Category == Category.None
                || (column.CheckPlaceholder && value is string { Length: > 2 } unread && unread[0] == '<' && unread[^1] == '>'))
            {
                return false;
            }

            switch (column.Category)
            {
                case Category.Number:
                    text = Number(value, column.IsKey ? null : options.NumericDecimals);
                    return value is not byte[];
                case Category.Boolean:
                    text = Truth(value);
                    return value is not byte[];
                case Category.DateTime:
                    text = Moment(value, column.CompareUnit);
                    return value is not byte[];
                case Category.Binary:
                    text = value is byte[] bytes ? Convert.ToHexString(bytes) : null;
                    return text is not null;
                default:
                    var raw = value is byte[] blob ? Convert.ToHexString(blob) : Invariant(value);
                    if (column.Category == Category.Guid && value is not System.Guid && System.Guid.TryParse(raw, out var id))
                    {
                        raw = id.ToString("D");
                    }
                    else if (column.Category == Category.Json)
                    {
                        raw = Json(raw);
                    }

                    if (column.TrimEnd)
                    {
                        raw = raw.TrimEnd(' ');
                    }

                    text = column.EmptyIsNull && raw.Length == 0 ? null : raw;
                    return true;
            }
        }

        private static string Invariant(object value) => value switch
        {
            string s => s,
            bool flag => flag ? "true" : "false",
            double d => d.ToString("R", CultureInfo.InvariantCulture),
            float f => f.ToString("R", CultureInfo.InvariantCulture),
            DateTime date => date.ToString("O", CultureInfo.InvariantCulture),
            DateTimeOffset date => date.ToString("O", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            System.Collections.IEnumerable items => "[" + string.Join(",", items.Cast<object?>().Select(i => i is null ? "null" : Invariant(i))) + "]",
            _ => value.ToString() ?? string.Empty,
        };

        private static string Number(object value, int? decimals)
        {
            if (value is bool flag)
            {
                return flag ? "1" : "0";
            }

            // Whole numbers are already in the canonical form.
            if (value is int or long or short or byte or sbyte or ushort or uint or ulong or BigInteger)
            {
                return Invariant(value);
            }

            if (value is not decimal number)
            {
                // What a decimal would round (or not take) is compared by its digits: two different numbers are never the same.
                var raw = Invariant(value);
                if (!decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                    || (decimals is null && !NumberText.IsExact(raw, number)))
                {
                    return NumberText.Normalize(raw);
                }
            }

            if (decimals is { } places)
            {
                number = Math.Round(number, Math.Clamp(places, 0, 28), MidpointRounding.AwayFromZero);
            }

            // Without trailing zeros, and never "-0".
            return number == 0 ? "0" : number.ToString("0.############################", CultureInfo.InvariantCulture);
        }

        private static string Truth(object value)
        {
            if (value is bool flag)
            {
                return flag ? "1" : "0";
            }

            var raw = Invariant(value);
            return raw.ToUpperInvariant() switch
            {
                "TRUE" or "T" or "YES" => "1",
                "FALSE" or "F" or "NO" => "0",
                _ => Number(raw, null),
            };
        }

        private static string? Moment(object value, long unit)
        {
            switch (value)
            {
                case DateTime date:
                    return Cut(date.Kind == DateTimeKind.Local ? date.ToUniversalTime().Ticks : date.Ticks, unit);
                case DateTimeOffset date:
                    return Cut(date.UtcTicks, unit);
                case DateOnly day:
                    return Cut(day.ToDateTime(TimeOnly.MinValue).Ticks, unit);
                case TimeSpan time:
                    return "t" + Cut(time.Ticks, Math.Min(unit, TimeSpan.TicksPerSecond));
                case TimeOnly time:
                    return "t" + Cut(time.Ticks, Math.Min(unit, TimeSpan.TicksPerSecond));
                default:
                    var raw = Invariant(value);
                    if (raw.StartsWith("0000-00-00", StringComparison.Ordinal))
                    {
                        return null;
                    }

                    if (TimeText().IsMatch(raw) && TimeSpan.TryParse(raw, CultureInfo.InvariantCulture, out var span))
                    {
                        return "t" + Cut(span.Ticks, Math.Min(unit, TimeSpan.TicksPerSecond));
                    }

                    return DateTimeOffset.TryParse(
                        raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
                        ? Cut(parsed.UtcTicks, unit)
                        : "s" + raw;
            }
        }

        private static string Cut(long ticks, long unit) => (ticks - (ticks % unit)).ToString(CultureInfo.InvariantCulture);

        // Objects with their properties in order, so that a database that reorders them does not differ.
        private static string Json(string text)
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                var output = new ArrayBufferWriter<byte>(text.Length + 16);
                using (var writer = new Utf8JsonWriter(output))
                {
                    Write(writer, document.RootElement);
                }

                return Encoding.UTF8.GetString(output.WrittenSpan);
            }
            catch (JsonException)
            {
                return text;
            }
        }

        private static void Write(Utf8JsonWriter writer, JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    writer.WriteStartObject();
                    foreach (var property in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                    {
                        writer.WritePropertyName(property.Name);
                        Write(writer, property.Value);
                    }

                    writer.WriteEndObject();
                    break;
                case JsonValueKind.Array:
                    writer.WriteStartArray();
                    foreach (var item in element.EnumerateArray())
                    {
                        Write(writer, item);
                    }

                    writer.WriteEndArray();
                    break;
                default:
                    element.WriteTo(writer);
                    break;
            }
        }
    }
}
