namespace MyDataAdministrator.Domain.Common;

/// <summary>Identifies a saved connection profile.</summary>
/// <param name="Value">Underlying identifier.</param>
public readonly record struct ConnectionId(Guid Value)
{
    /// <summary>Creates a new random identifier.</summary>
    public static ConnectionId New() => new(Guid.NewGuid());

    /// <inheritdoc />
    public override string ToString() => Value.ToString();
}

/// <summary>Identifies an open database session.</summary>
/// <param name="Value">Underlying identifier.</param>
public readonly record struct SessionId(Guid Value)
{
    /// <summary>Creates a new random identifier.</summary>
    public static SessionId New() => new(Guid.NewGuid());

    /// <inheritdoc />
    public override string ToString() => Value.ToString();
}

/// <summary>Identifies a single user operation, such as one query execution.</summary>
/// <param name="Value">Underlying identifier.</param>
public readonly record struct OperationId(Guid Value)
{
    /// <summary>Creates a new random identifier.</summary>
    public static OperationId New() => new(Guid.NewGuid());

    /// <inheritdoc />
    public override string ToString() => Value.ToString();
}

/// <summary>
/// Identifies an official connector, e.g. <c>sqlite</c>. Comparison ignores case.
/// </summary>
public readonly record struct ConnectorId
{
    /// <summary>Creates a connector identifier.</summary>
    /// <param name="value">Non-empty identifier.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is empty or whitespace.</exception>
    public ConnectorId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim();
    }

    /// <summary>The identifier text.</summary>
    public string Value { get; }

    /// <inheritdoc />
    public bool Equals(ConnectorId other) =>
        string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override int GetHashCode() =>
        Value is null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    /// <inheritdoc />
    public override string ToString() => Value ?? string.Empty;
}
