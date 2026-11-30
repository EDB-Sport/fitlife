using System.Net;

namespace MemberPortal.Web.Clients;

/// <summary>Placeholder until the red test is green (#730).</summary>
/// <typeparam name="T">The value.</typeparam>
public sealed class ClientResult<T>
{
    /// <summary>Whether the call was ok.</summary>
    public bool IsOk { get; }

    /// <summary>The value.</summary>
    public T? Value { get; }

    /// <summary>The status.</summary>
    public HttpStatusCode Status { get; }

    /// <summary>The code.</summary>
    public string Code { get; } = "unset";
}

/// <summary>Placeholder until the red test is green (#730).</summary>
public static class ClientResult
{
    /// <summary>Not built yet.</summary>
    /// <typeparam name="T">The value.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>An unset result.</returns>
    public static ClientResult<T> Ok<T>(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new ClientResult<T>();
    }

    /// <summary>Not built yet.</summary>
    /// <typeparam name="T">The value.</typeparam>
    /// <param name="status">The status.</param>
    /// <param name="code">The code.</param>
    /// <returns>An unset result.</returns>
    public static ClientResult<T> Problem<T>(HttpStatusCode status, string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentOutOfRangeException.ThrowIfEqual(status, (HttpStatusCode)0);
        return new ClientResult<T>();
    }
}
