using System.Net;
using DataWorkbench.Application.Connectors;
using DataWorkbench.Domain.Net;
using Microsoft.Extensions.Logging;

namespace DataWorkbench.Infrastructure.Connectors;

/// <summary>
/// Resolves a URL's host and blocks the fetch if the scheme is not http/https or any resolved
/// address is internal (see <see cref="PrivateIpClassifier"/>). Blocking on <em>any</em>
/// blocked address, not just all, closes the split-result rebinding trick. It logs the host
/// and never the request — an outbound request may carry a bearer token in its headers.
/// </summary>
public sealed class SsrfGuard(ILogger<SsrfGuard> logger) : ISsrfGuard
{
    public async Task<IReadOnlyList<IPAddress>> ValidateAsync(Uri url, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);

        if (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)
        {
            throw new SsrfBlockedException($"Only http and https URLs can be fetched, not '{url.Scheme}'.");
        }

        var host = url.Host;
        logger.LogInformation("Validating outbound fetch to host {Host}", host);

        var addresses = IPAddress.TryParse(host, out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(host, cancellationToken);

        if (addresses.Length == 0)
        {
            throw new SsrfBlockedException($"The host '{url.Host}' could not be resolved.");
        }

        foreach (var address in addresses)
        {
            if (PrivateIpClassifier.IsBlocked(address, out var reason))
            {
                throw new SsrfBlockedException($"The host '{url.Host}' resolves to a blocked address ({reason}).");
            }
        }

        return addresses;
    }
}
