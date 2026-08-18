# 0004 — SSRF guard resolves DNS, validates IPs, and pins the connection

## Context

The API connector fetches a user-supplied URL from the server. That is a request from inside
our network, and the obvious mistakes are all exploitable: validating the hostname string
(defeated by DNS rebinding), trusting the HTTP stack to follow redirects (a redirect can jump
to `169.254.169.254`), or only checking IPv4 (bypassed by an IPv4-mapped IPv6 address).

## Decision

`ISsrfGuard` resolves the host, then validates the **resolved addresses** with a pure
`PrivateIpClassifier` that blocks loopback, RFC1918, link-local (including the cloud-metadata
address), carrier-grade NAT, IPv6 link-local/unique-local/site-local/multicast, the
unspecified address, and IPv4-mapped disguises. It blocks if **any** resolved address is
internal, and allows only http/https.

The `SafeApiFetcher` follows redirects **manually**, at most three, re-validating every hop; it
requires a JSON content type and enforces the size cap while streaming. The underlying
`HttpClient` disables automatic redirects and, via a `ConnectCallback`, re-checks the address
at connect time and connects only to a validated one — closing the rebinding window between
the guard's check and the actual TCP connection.

Every bullet above is a test case (`PrivateIpClassifierTests`, `SsrfGuardTests`,
`SafeApiFetcherTests`). The guard logs the host, never the request headers, which may carry a
bearer token.

## Consequences

- DNS rebinding, redirect-to-internal, and mapped-address tricks are all closed.
- The `ConnectCallback` re-resolves, a small duplicated check that is deliberate defence in
  depth against TOCTOU.
- Only JSON APIs are supported, which matches the ingestion model (JSON → table).
