using MyDataAdministrator.Security;
using Serilog.Core;
using Serilog.Events;

namespace MyDataAdministrator.Infrastructure.Logging;

/// <summary>Passes every string property of a log event through the redactor.</summary>
public sealed class RedactingEnricher(ISensitiveDataRedactor redactor) : ILogEventEnricher
{
    /// <inheritdoc />
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);

        foreach (var (name, value) in logEvent.Properties.ToArray())
        {
            var redacted = Redact(value);
            if (!ReferenceEquals(redacted, value))
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(name, redacted));
            }
        }
    }

    private LogEventPropertyValue Redact(LogEventPropertyValue value) => value switch
    {
        ScalarValue { Value: string text } => RedactText(value, text),
        SequenceValue sequence => RedactSequence(sequence),
        StructureValue structure => RedactStructure(structure),
        DictionaryValue dictionary => RedactDictionary(dictionary),
        _ => value,
    };

    private LogEventPropertyValue RedactText(LogEventPropertyValue original, string text)
    {
        var masked = redactor.Redact(text);
        return string.Equals(masked, text, StringComparison.Ordinal) ? original : new ScalarValue(masked);
    }

    private LogEventPropertyValue RedactSequence(SequenceValue sequence)
    {
        var items = sequence.Elements.Select(Redact).ToArray();
        return items.SequenceEqual(sequence.Elements) ? sequence : new SequenceValue(items);
    }

    private LogEventPropertyValue RedactStructure(StructureValue structure)
    {
        var properties = structure.Properties.Select(p => new LogEventProperty(p.Name, Redact(p.Value))).ToArray();
        return properties.Select(p => p.Value).SequenceEqual(structure.Properties.Select(p => p.Value))
            ? structure
            : new StructureValue(properties, structure.TypeTag);
    }

    private LogEventPropertyValue RedactDictionary(DictionaryValue dictionary)
    {
        var elements = dictionary.Elements.Select(e => new KeyValuePair<ScalarValue, LogEventPropertyValue>(e.Key, Redact(e.Value))).ToArray();
        return elements.Select(e => e.Value).SequenceEqual(dictionary.Elements.Select(e => e.Value))
            ? dictionary
            : new DictionaryValue(elements);
    }
}
