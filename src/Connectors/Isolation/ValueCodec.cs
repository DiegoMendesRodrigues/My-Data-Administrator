using System.Globalization;

namespace MyDataAdministrator.Connectors.Isolation;

/// <summary>
/// Wire format of values: a tag and the value in invariant terms. Types outside the supported set cross as text,
/// and the column is declared as text, so the parent never sees a driver type.
/// </summary>
internal static class ValueCodec
{
    private const byte TNull = 0, TBool = 1, TByte = 2, TSByte = 3, TInt16 = 4, TUInt16 = 5, TInt32 = 6, TUInt32 = 7, TInt64 = 8, TUInt64 = 9,
        TSingle = 10, TDouble = 11, TDecimal = 12, TString = 13, TChar = 14, TDateTime = 15, TDateTimeOffset = 16, TTimeSpan = 17, TGuid = 18,
        TBytes = 19, TDateOnly = 20, TTimeOnly = 21;

    private static readonly Type[] Supported =
    [
        typeof(bool), typeof(byte), typeof(sbyte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong),
        typeof(float), typeof(double), typeof(decimal), typeof(string), typeof(char), typeof(DateTime), typeof(DateTimeOffset),
        typeof(TimeSpan), typeof(Guid), typeof(byte[]), typeof(DateOnly), typeof(TimeOnly),
    ];

    /// <summary>The type that crosses the wire for a driver type: itself when supported, text otherwise.</summary>
    public static Type WireType(Type driverType) => Array.IndexOf(Supported, driverType) >= 0 ? driverType : typeof(string);

    /// <summary>Resolves a type name sent by the host, only within the supported set.</summary>
    public static Type ResolveType(string name) => Supported.FirstOrDefault(t => t.FullName == name) ?? typeof(string);

    public static void Write(BinaryWriter w, object? value, Type wireType)
    {
        if (value is null or DBNull)
        {
            w.Write(TNull);
            return;
        }

        if (wireType == typeof(string) && value is not string)
        {
            value = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        switch (value)
        {
            case bool v: w.Write(TBool); w.Write(v); break;
            case byte v: w.Write(TByte); w.Write(v); break;
            case sbyte v: w.Write(TSByte); w.Write(v); break;
            case short v: w.Write(TInt16); w.Write(v); break;
            case ushort v: w.Write(TUInt16); w.Write(v); break;
            case int v: w.Write(TInt32); w.Write(v); break;
            case uint v: w.Write(TUInt32); w.Write(v); break;
            case long v: w.Write(TInt64); w.Write(v); break;
            case ulong v: w.Write(TUInt64); w.Write(v); break;
            case float v: w.Write(TSingle); w.Write(v); break;
            case double v: w.Write(TDouble); w.Write(v); break;
            case decimal v: w.Write(TDecimal); w.Write(v); break;
            case string v: w.Write(TString); w.Write(v); break;
            case char v: w.Write(TChar); w.Write(v); break;
            case DateTime v: w.Write(TDateTime); w.Write(v.Ticks); w.Write((byte)v.Kind); break;
            case DateTimeOffset v: w.Write(TDateTimeOffset); w.Write(v.Ticks); w.Write((short)v.Offset.TotalMinutes); break;
            case TimeSpan v: w.Write(TTimeSpan); w.Write(v.Ticks); break;
            case Guid v: w.Write(TGuid); w.Write(v.ToByteArray()); break;
            case byte[] v: w.Write(TBytes); w.Write(v.Length); w.Write(v); break;
            case DateOnly v: w.Write(TDateOnly); w.Write(v.DayNumber); break;
            case TimeOnly v: w.Write(TTimeOnly); w.Write(v.Ticks); break;
            default:
                w.Write(TString);
                w.Write(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
                break;
        }
    }

    public static object? Read(BinaryReader r) => r.ReadByte() switch
    {
        TNull => null,
        TBool => r.ReadBoolean(),
        TByte => r.ReadByte(),
        TSByte => r.ReadSByte(),
        TInt16 => r.ReadInt16(),
        TUInt16 => r.ReadUInt16(),
        TInt32 => r.ReadInt32(),
        TUInt32 => r.ReadUInt32(),
        TInt64 => r.ReadInt64(),
        TUInt64 => r.ReadUInt64(),
        TSingle => r.ReadSingle(),
        TDouble => r.ReadDouble(),
        TDecimal => r.ReadDecimal(),
        TString => r.ReadString(),
        TChar => r.ReadChar(),
        TDateTime => new DateTime(r.ReadInt64(), (DateTimeKind)r.ReadByte()),
        TDateTimeOffset => new DateTimeOffset(r.ReadInt64(), TimeSpan.FromMinutes(r.ReadInt16())),
        TTimeSpan => new TimeSpan(r.ReadInt64()),
        TGuid => new Guid(r.ReadBytes(16)),
        TBytes => r.ReadBytes(r.ReadInt32()),
        TDateOnly => DateOnly.FromDayNumber(r.ReadInt32()),
        TTimeOnly => new TimeOnly(r.ReadInt64()),
        _ => throw new InvalidDataException("Unknown value tag."),
    };
}
