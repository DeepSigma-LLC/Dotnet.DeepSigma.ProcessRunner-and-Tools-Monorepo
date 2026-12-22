using DeepSigma.Core.Monads;

namespace DeepSigma.ProcessRunner.Internal;

/// <summary>
/// Map and Bind for <see cref="ResultMonad{T}"/>, which DeepSigma.Core 2.0 does not provide.
/// </summary>
/// <remarks>
/// Compiled into every package as an internal file (see src/Directory.Build.props), so it adds nothing to
/// any public API. Move these into DeepSigma.Core when it gains them, and delete this file.
/// <see cref="ResultMonad{T}"/> is a closed union, so a switch over its two cases is exhaustive: no default arm.
/// </remarks>
internal static class ResultExtensions
{
    // SuccessResult<T>.Result is declared nullable, but every success this library creates holds a value,
    // hence the '!' below.

    /// <summary>Transforms a success value; passes an error through unchanged.</summary>
    public static ResultMonad<TOut> Map<TIn, TOut>(this ResultMonad<TIn> result, Func<TIn, TOut> map) => result switch
    {
        SuccessResult<TIn> success => new SuccessResult<TOut>(map(success.Result!)),
        ErrorResult error => error,
    };

    /// <summary>Continues with a step that can itself fail; passes an error through unchanged.</summary>
    public static ResultMonad<TOut> Bind<TIn, TOut>(this ResultMonad<TIn> result, Func<TIn, ResultMonad<TOut>> bind) => result switch
    {
        SuccessResult<TIn> success => bind(success.Result!),
        ErrorResult error => error,
    };

    /// <summary><see cref="Map{TIn,TOut}(ResultMonad{TIn},Func{TIn,TOut})"/> for a result that is still being computed.</summary>
    public static async Task<ResultMonad<TOut>> Map<TIn, TOut>(this Task<ResultMonad<TIn>> result, Func<TIn, TOut> map) =>
        (await result.ConfigureAwait(false)).Map(map);
}
