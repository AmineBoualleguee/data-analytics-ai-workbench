# 0006 — FluentAssertions pinned to the 7.x Apache-2.0 line

## Context

The brief names FluentAssertions as the assertion library and also forbids paid or
trial-licensed components. In January 2025 FluentAssertions 8.0 moved to a paid commercial
(Xceed) licence. The two requirements collide at version 8.

## Decision

Pin FluentAssertions to `7.2.0`, the last release under the free Apache-2.0 licence, via
central package management. A `LicensingGuardTests` unit test reads the loaded assembly
version and fails the build if it is ever bumped to 8.0 or later.

## Consequences

- Both requirements are satisfied: the named library is used, and nothing paid is pulled in.
- We forgo FluentAssertions 8.x features and fixes. If a future need outweighs that, the
  free fork AwesomeAssertions is a drop-in alternative; revisit then.
- The constraint is enforced by a test, not by a comment someone can miss.
