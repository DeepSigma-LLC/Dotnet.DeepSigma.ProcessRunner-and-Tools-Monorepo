using DeepSigma.Core.Monads;
using Xunit;

namespace DeepSigma.TestSupport;

/// <summary>Helpers for asserting on <see cref="ResultMonad{T}"/> values.</summary>
internal static class TestResults
{
    /// <summary>The success value; rethrows the error's exception so the test fails with the real cause.</summary>
    public static T Value<T>(ResultMonad<T> result) => result switch
    {
        SuccessResult<T> success => success.Result!,
        ErrorResult error => throw error.Exception,
    };

    /// <summary>The error's exception; fails the test if the result is a success.</summary>
    public static Exception Error<T>(ResultMonad<T> result) => result switch
    {
        ErrorResult error => error.Exception,
        SuccessResult<T> success => throw new Xunit.Sdk.XunitException($"Expected an error, but got success: {success.Result}"),
    };
}
