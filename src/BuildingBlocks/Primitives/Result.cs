using System.Diagnostics.CodeAnalysis;

namespace MyDataAdministrator.BuildingBlocks;

/// <summary>
/// The outcome of an operation that can fail in an expected way. Unexpected programming errors
/// are exceptions, not failed results (DADS §6.1).
/// </summary>
/// <typeparam name="T">Type of the success value.</typeparam>
public sealed class Result<T>
{
    private readonly T? _value;

    private Result(T? value, Error? error)
    {
        _value = value;
        Error = error;
    }

    /// <summary>Whether the operation succeeded.</summary>
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    /// <summary>Whether the operation failed, including cancellation.</summary>
    [MemberNotNullWhen(true, nameof(Error))]
    public bool IsFailure => Error is not null;

    /// <summary>Whether the operation was cancelled.</summary>
    public bool IsCancelled => Error?.Category == ErrorCategory.Cancellation;

    /// <summary>Whether the operation failed because a capability is not supported.</summary>
    public bool IsUnsupported => Error?.Category == ErrorCategory.UnsupportedCapability;

    /// <summary>The failure, or <see langword="null"/> on success.</summary>
    public Error? Error { get; }

    /// <summary>The success value.</summary>
    /// <exception cref="InvalidOperationException">The result is a failure.</exception>
    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"Result is a failure ({Error.Code}); it has no value.");

    /// <summary>Creates a successful result.</summary>
    public static Result<T> Success(T value) => new(value, null);

    /// <summary>Creates a failed result.</summary>
    public static Result<T> Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(default, error);
    }

    /// <summary>Creates a cancelled result.</summary>
    public static Result<T> Cancelled() => new(default, Error.Cancelled);

    /// <summary>Converts a value into a successful result.</summary>
    public static implicit operator Result<T>(T value) => Success(value);

    /// <summary>Converts an error into a failed result.</summary>
    public static implicit operator Result<T>(Error error) => Failure(error);

    /// <summary>Transforms the success value, propagating a failure unchanged.</summary>
    public Result<TOut> Map<TOut>(Func<T, TOut> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return IsSuccess ? Result<TOut>.Success(map(_value!)) : Result<TOut>.Failure(Error);
    }

    /// <summary>Chains an operation that can fail, propagating a failure unchanged.</summary>
    public Result<TOut> Bind<TOut>(Func<T, Result<TOut>> bind)
    {
        ArgumentNullException.ThrowIfNull(bind);
        return IsSuccess ? bind(_value!) : Result<TOut>.Failure(Error);
    }

    /// <inheritdoc />
    public override string ToString() => IsSuccess ? $"Success({_value})" : $"Failure({Error.Code})";
}

/// <summary>
/// Helpers for results without a value.
/// </summary>
public static class Result
{
    /// <summary>A successful result without a value.</summary>
    public static Result<Unit> Success() => Result<Unit>.Success(Unit.Value);

    /// <summary>A failed result without a value.</summary>
    public static Result<Unit> Failure(Error error) => Result<Unit>.Failure(error);
}
