using System.Net;

namespace DataWorkbench.Application.Connectors;

/// <summary>Thrown when a user-supplied URL is unsafe for the server to fetch.</summary>
public sealed class SsrfBlockedException(string message) : Exception(message);

/// <summary>
/// Guards server-side fetches of user-supplied URLs against SSRF. A URL a user hands us is a
/// request from inside our network; this validates the scheme, resolves DNS, and checks the
/// resolved addresses (not just the hostname, which DNS rebinding defeats).
/// </summary>
public interface ISsrfGuard
{
    /// <summary>
    /// Validates the URL's scheme and resolves its host, throwing
    /// <see cref="SsrfBlockedException"/> if the scheme is not http/https or any resolved
    /// address is private, loopback, link-local, or otherwise internal. Returns the resolved
    /// addresses so the caller can pin the connection to them.
    /// </summary>
    Task<IReadOnlyList<IPAddress>> ValidateAsync(Uri url, CancellationToken cancellationToken);
}
