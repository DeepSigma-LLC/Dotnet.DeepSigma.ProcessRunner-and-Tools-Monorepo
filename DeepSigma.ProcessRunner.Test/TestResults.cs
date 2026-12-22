using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Execution;

namespace DeepSigma.ProcessRunner.Test;

/// <summary>Helpers for asserting on <see cref="ResultMonad{T}"/> values.</summary>
internal static class TestResults
{
    public static ProcessResult Unwrap(ResultMonad<ProcessResult> result) => result switch
    {
        SuccessResult<ProcessResult> { Result: { } value } => value,
        ErrorResult error => throw error.Exception,
        _ => throw new InvalidOperationException("Unexpected terminal result.")
    };

    public static Exception ErrorOf<T>(ResultMonad<T> result) => result switch
    {
        ErrorResult error => error.Exception,
        _ => throw new InvalidOperationException("Expected an error result.")
    };
}
