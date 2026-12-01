using System.Net;

namespace MemberPortal.Web.Clients;

/// <summary>
/// What a portal client's call gave (#730): ok with the value, or a problem with the service's status and <c>code</c>. A page maps
/// <see cref="Code"/> to a Danish sentence with <see cref="ErrorSentences.ForCode"/>; a code it has no sentence for, or none at
/// all, gives <see cref="ErrorSentences.Generic"/>. A service that can't be reached is still the client's "unavailable" exception.
/// Made by <see cref="ClientResult.Ok{T}(T)"/> and <see cref="ClientResult.Problem{T}"/>.
/// </summary>
/// <typeparam name="T">The value of an ok call.</typeparam>
public sealed record ClientResult<T>
{
    internal ClientResult(bool isOk, T? value, HttpStatusCode status, string code)
    {
        IsOk = isOk;
        Value = value;
        Status = status;
        Code = code;
    }

    /// <summary>Whether the service did what was asked.</summary>
    public bool IsOk { get; }

    /// <summary>The value of an ok call; the default for a problem.</summary>
    public T? Value { get; }

    /// <summary>The status of a problem, e.g. 409; <see cref="HttpStatusCode.OK"/> for an ok call.</summary>
    public HttpStatusCode Status { get; }

    /// <summary>The problem details' <c>code</c>, compared exactly as the service sends it; empty for an ok call or a problem without one.</summary>
    public string Code { get; }
}

/// <summary>Makes a <see cref="ClientResult{T}"/>.</summary>
public static class ClientResult
{
    /// <summary>An ok call with its value.</summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="value">What the service answered.</param>
    /// <returns>The result.</returns>
    public static ClientResult<T> Ok<T>(T value)
    {
        return new ClientResult<T>(isOk: true, value, HttpStatusCode.OK, string.Empty);
    }

    /// <summary>An ok call with its value and the status the service answered, such as 201 or 204 (#719's flow buttons show it).</summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="value">What the service answered.</param>
    /// <param name="status">The service's status.</param>
    /// <returns>The result.</returns>
    public static ClientResult<T> Ok<T>(T value, HttpStatusCode status)
    {
        return new ClientResult<T>(isOk: true, value, status, string.Empty);
    }

    /// <summary>A problem with the service's status and <c>code</c>.</summary>
    /// <typeparam name="T">The value's type an ok call would have had.</typeparam>
    /// <param name="status">The service's status.</param>
    /// <param name="code">The problem details' <c>code</c>, or empty when it had none (<see cref="ProblemDetailsReader.ReadCodeAsync"/>).</param>
    /// <returns>The result.</returns>
    public static ClientResult<T> Problem<T>(HttpStatusCode status, string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return new ClientResult<T>(isOk: false, value: default, status, code);
    }
}
