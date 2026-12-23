using DeepSigma.Core.Monads;
using Xunit;

namespace DeepSigma.TestSupport;

/// <summary>Helpers for asserting on <see cref="ResultMonad{T}"/> values.</summary>
internal static class TestResults
{
    /// <summary>The success value; rethrows the error's exception so the test fails with the real cause.</summary>
    public static T Value<T>(ResultMonad<T> result) =>
        result.Match(value => value, error => throw error);

    /// <summary>The success value; throws the errors (as an <see cref="AggregateException"/>) so the test fails with the real causes.</summary>
    public static T Value<T>(ResultMonadMultiError<T> result) =>
        result.Match(value => value, errors => throw new AggregateException(errors));

    /// <summary>The error's exception; fails the test if the result is a success.</summary>
    public static Exception Error<T>(ResultMonad<T> result) =>
        result.Match(value => throw new Xunit.Sdk.XunitException($"Expected an error, but got success: {value}"), error => error);
}
