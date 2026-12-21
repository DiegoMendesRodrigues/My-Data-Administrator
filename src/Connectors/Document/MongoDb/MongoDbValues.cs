using System.Globalization;
using MongoDB.Bson;
using MongoDB.Bson.IO;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>BSON values to the CLR values the grid shows, and BSON type names.</summary>
internal static class MongoDbValues
{
    private static readonly JsonWriterSettings Relaxed = new() { OutputMode = JsonOutputMode.RelaxedExtendedJson };

    public static string TypeName(BsonValue value) => value.BsonType switch
    {
        BsonType.String => "string",
        BsonType.Int32 => "int32",
        BsonType.Int64 => "int64",
        BsonType.Double => "double",
        BsonType.Decimal128 => "decimal128",
        BsonType.Boolean => "bool",
        BsonType.DateTime => "date",
        BsonType.ObjectId => "objectId",
        BsonType.Binary => "binary",
        BsonType.Document => "document",
        BsonType.Array => "array",
        BsonType.Null or BsonType.Undefined => "null",
        var other => other.ToString().ToLowerInvariant(),
    };

    public static object? ToClr(BsonValue value) => value.BsonType switch
    {
        BsonType.Null or BsonType.Undefined => null,
        BsonType.String => value.AsString,
        BsonType.Int32 => (long)value.AsInt32,
        BsonType.Int64 => value.AsInt64,
        BsonType.Double => value.AsDouble,
        BsonType.Boolean => value.AsBoolean,
        BsonType.DateTime => value.ToUniversalTime(),
        BsonType.ObjectId => value.AsObjectId.ToString(),
        BsonType.Binary when value.AsBsonBinaryData.SubType == BsonBinarySubType.Binary => value.AsBsonBinaryData.Bytes,
        BsonType.Decimal128 => Decimal128ToClr(value.AsDecimal128),
        BsonType.Document or BsonType.Array => value.ToJson(Relaxed),
        _ => value.ToJson(Relaxed),
    };

    public static string? ToText(object? value) =>
        value is null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);

    private static object Decimal128ToClr(Decimal128 value)
    {
        try
        {
            return Decimal128.ToDecimal(value);
        }
        catch (OverflowException)
        {
            return value.ToString();
        }
    }
}
