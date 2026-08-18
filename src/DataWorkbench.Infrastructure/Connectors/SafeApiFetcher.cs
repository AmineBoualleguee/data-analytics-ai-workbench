using System.Net;
using System.Net.Http.Headers;
using System.Text;
using DataWorkbench.Application.Connectors;

namespace DataWorkbench.Infrastructure.Connectors;

/// <summary>Bounds on a user-URL fetch: redirects, response size, and timeout.</summary>
public sealed class ApiFetchOptions
{
    public int MaxRedirects { get; init; } = 3;
    public long MaxBytes { get; init; } = 5_000_000;
    public int TimeoutSeconds { get; init; } = 15;
}

/// <summary>
/// Fetches JSON from a user-supplied URL safely. Redirects are followed manually, at most
/// <see cref="ApiFetchOptions.MaxRedirects"/> times, and every hop is re-validated through the
/// <see cref="ISsrfGuard"/> — an auto-followed redirect could jump to an internal address. The
/// response must be JSON and within the size cap, which is enforced while streaming so an
/// oversized body is abandoned early. The underlying HttpClient (configured in DI) also pins
/// each connection to a validated address and disables automatic redirects.
/// </summary>
public sealed class SafeApiFetcher(HttpClient http, ISsrfGuard guard, ApiFetchOptions options)
{
    public async Task<string> FetchJsonAsync(Uri url, CancellationToken cancellationToken)
    {
        var current = url;
        for (var hop = 0; hop <= options.MaxRedirects; hop++)
        {
            await guard.ValidateAsync(current, cancellationToken);

            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            if (IsRedirect(response.StatusCode))
            {
                var location = response.Headers.Location
                    ?? throw new SsrfBlockedException("The server sent a redirect with no destination.");
                current = new Uri(current, location);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new SsrfBlockedException($"The request failed with status {(int)response.StatusCode}.");
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (!IsJson(mediaType))
            {
                throw new SsrfBlockedException($"Expected a JSON response but got '{mediaType ?? "no content type"}'.");
            }

            return await ReadCappedAsync(response.Content, cancellationToken);
        }

        throw new SsrfBlockedException($"The URL redirected more than {options.MaxRedirects} times.");
    }

    private async Task<string> ReadCappedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is { } declared && declared > options.MaxBytes)
        {
            throw new SsrfBlockedException("The response is larger than the allowed size.");
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        long total = 0;
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            total += read;
            if (total > options.MaxBytes)
            {
                throw new SsrfBlockedException("The response is larger than the allowed size.");
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static bool IsRedirect(HttpStatusCode status) => status is
        HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
        or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    private static bool IsJson(string? mediaType) =>
        mediaType is not null
        && (mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));
}
