# Build progress

The build proceeds in phases. After each phase the build must be green and all tests
passing before the phase is committed. Phases 3–6 work end to end with hardcoded SQL before
the model appears, so that when answers are later wrong we know the plumbing is sound and
the model is the variable.

| # | Phase | Status |
|---|-------|--------|
| 1 | Skeleton, layering test, CI, health checks | ✅ done |
| 2 | Postgres, roles, connections, Testcontainers harness | ⬜ |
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
