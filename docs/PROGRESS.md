# Build progress

The build proceeds in phases. After each phase the build must be green and all tests
passing before the phase is committed. Phases 3–6 work end to end with hardcoded SQL before
the model appears, so that when answers are later wrong we know the plumbing is sound and
the model is the variable.

| # | Phase | Status |
|---|-------|--------|
| 1 | Skeleton, layering test, CI, health checks | ✅ done |
| 2 | Postgres, roles, connections, Testcontainers harness | ✅ done |
| 3 | File ingestion (CSV/XLSX) | ⬜ |
| 4 | Profiling | ⬜ |
| 5 | Cleaning workbench and version ledger | ⬜ |
| 6 | Sanitiser and read-only executor | ⬜ |
| 7 | Ollama client | ⬜ |
| 8 | Design tokens and static layout shell | ⬜ |
| 9 | Schema ribbon, answer cards, chart recommender | ⬜ |
| 10 | Dashboard, pinning, report export | ⬜ |
| 11 | API connector and SSRF guard | ⬜ |
| 12 | External database connector | ⬜ |
| 13 | Docker and compose | ⬜ |
| 14 | ADRs and polish | ⬜ |

## Phase 1 — skeleton, layering test, CI, health checks

- Solution `DataWorkbench.slnx` (.NET 10, new `.slnx` format).
- Four source projects: `Domain`, `Application`, `Infrastructure`, `Web` (Blazor Server,
  interactive server render mode).
- Layering `Domain <- Application <- Infrastructure <- Web` enforced by
  `DataWorkbench.ArchitectureTests` using NetArchTest.
- Central Package Management (`Directory.Packages.props`); shared build settings
  (`Directory.Build.props`) with nullable, implicit usings, warnings-as-errors, and
  latest-recommended analysis.
- FluentAssertions pinned to 7.2.0 (last Apache-2.0 release); a licensing-guard unit test
  fails the build if it ever crosses to the commercial 8.x line.
- Health checks: `/health/live` (liveness, no dependency checks) and `/health/ready`
  (readiness, only checks tagged `ready`; Postgres and Ollama probes are added later).
  Proven by an in-memory `WebApplicationFactory` integration test.
- CI (`.github/workflows/ci.yml`): restore, build with warnings-as-errors, run the full
  suite. Never pulls an Ollama model.

Tests: layering (3), health endpoints (2), licensing guard (1) — all green.

## Phase 2 — Postgres, roles, connections, Testcontainers harness

- `db/init/01-roles.sql`: the single source of truth for the privilege model (security
  layer 1). Two roles — `app_owner` (owns objects, does DDL, not a superuser) and
  `analyst_ro` (the only role model-generated SQL ever runs as). Analyst carries
  server-enforced guard rails via role settings: `default_transaction_read_only`,
  `statement_timeout=10s`, `lock_timeout=3s`, `idle_in_transaction_session_timeout=15s`.
  `PUBLIC` is stripped of its default schema and database privileges. The script is
  secret-free and database-agnostic (grants resolved via `current_database()`), so the
  same file runs unchanged in Compose and in tests.
- Two connection pools as distinct types: `OwnerDataSource` and `AnalystDataSource`. They
  are not interchangeable — the compiler stops the untrusted query path from ever being
  handed the owner pool. Pool sizes are bounded; the analyst pool size is also the cap on
  concurrent model-query executions.
- `DatabaseOptions` bound and validated on start; connection strings come from trusted
  deployment config (env), distinct from the user-supplied external-DB path built later.
- Postgres readiness check registered under the `ready` tag; Serilog wired as the logging
  backend with request logging.
- Testcontainers harness (`PostgresFixture`) runs the real init script against a throwaway
  Postgres, shared across the suite via an xUnit collection.

Tests: role attributes least-privilege, analyst read-only/timeout settings present, PUBLIC
cannot connect, owner can create a schema, analyst cannot; readiness healthy when Postgres
is up and 503 when it is down; liveness healthy regardless. Integration suite (8) all green.
