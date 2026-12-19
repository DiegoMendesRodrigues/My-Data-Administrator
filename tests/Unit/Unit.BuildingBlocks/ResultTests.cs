using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.UnitTests.BuildingBlocks;

public sealed class ResultTests
{
    private static readonly Error SampleError = Error.Validation("sample.invalid", "Invalid.");

    [Fact]
    public void Success_HasValueAndNoError()
    {
        var result = Result<int>.Success(42);

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Null(result.Error);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public void Failure_HasErrorAndValueThrows()
    {
        var result = Result<int>.Failure(SampleError);

        Assert.True(result.IsFailure);
        Assert.Same(SampleError, result.Error);
        var ex = Assert.Throws<InvalidOperationException>(() => result.Value);
        Assert.Contains("sample.invalid", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Failure_RejectsNullError() =>
        Assert.Throws<ArgumentNullException>(() => Result<int>.Failure(null!));

    [Fact]
    public void Cancelled_IsFailureWithCancellationCategory()
    {
        var result = Result<string>.Cancelled();

        Assert.True(result.IsFailure);
        Assert.True(result.IsCancelled);
        Assert.Equal(ErrorCategory.Cancellation, result.Error!.Category);
    }

    [Fact]
    public void Unsupported_IsDistinguishedFromOtherFailures()
    {
        Result<int> unsupported = Error.Unsupported("cap.x", "Not supported.");
        Result<int> other = SampleError;

        Assert.True(unsupported.IsUnsupported);
        Assert.False(other.IsUnsupported);
        Assert.False(other.IsCancelled);
    }

    [Fact]
    public void ImplicitConversions_CreateSuccessAndFailure()
    {
        Result<string> success = "ok";
        Result<string> failure = SampleError;

        Assert.True(success.IsSuccess);
        Assert.True(failure.IsFailure);
    }

    [Fact]
    public void Map_TransformsSuccessAndPropagatesFailure()
    {
        Assert.Equal(4, Result<int>.Success(2).Map(x => x * 2).Value);
        Assert.Same(SampleError, Result<int>.Failure(SampleError).Map(x => x * 2).Error);
    }

    [Fact]
    public void Bind_ChainsAndShortCircuits()
    {
        var called = false;
        Result<int> Next(int x)
        {
            called = true;
            return x + 1;
        }

        Assert.Equal(3, Result<int>.Success(2).Bind(Next).Value);
        called = false;
        var failed = Result<int>.Failure(SampleError).Bind(Next);
        Assert.False(called);
        Assert.Same(SampleError, failed.Error);
    }

    [Fact]
    public void NonGenericHelpers_UseUnit()
    {
        Assert.Equal(Unit.Value, Result.Success().Value);
        Assert.True(Result.Failure(SampleError).IsFailure);
    }
}
