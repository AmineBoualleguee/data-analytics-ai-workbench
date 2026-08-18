# Build progress

The build proceeds in phases. After each phase the build must be green and all tests
passing before the phase is committed. Phases 3–6 work end to end with hardcoded SQL before
the model appears, so that when answers are later wrong we know the plumbing is sound and
the model is the variable.

| # | Phase | Status |
|---|-------|--------|
| 1 | Skeleton, layering test, CI, health checks | ✅ done |
| 2 | Postgres, roles, connections, Testcontainers harness | ✅ done |
| 3 | File ingestion (CSV/XLSX) | ✅ done |
| 4 | Profiling | ✅ done |
| 5 | Cleaning workbench and version ledger | ✅ done |
| 6 | Sanitiser and read-only executor | ✅ done |
| 7 | Ollama client | ✅ done |
| 8 | Design tokens and static layout shell | ✅ done |
| 9 | Schema ribbon, answer cards, chart recommender | ✅ done |
| 10 | Dashboard, pinning, report export | ✅ done |
| 11 | API connector and SSRF guard | ✅ done |
| 12 | External database connector | ✅ done |
| 13 | Docker and compose | ✅ done |
| 14 | ADRs and polish | ✅ done |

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

## Phase 3 — file ingestion (CSV/XLSX)

- One connector interface, `IDataSourceConnector`, that file/API/external-DB all converge
  on. Phase 3 implements the file connector (CSV via CsvHelper with delimiter detection,
  XLSX via ExcelDataReader), re-openable because ingestion reads the source twice.
- Pure, table-driven Domain core:
  - `IdentifierNormalizer` — lowercase, non-alphanumeric→underscore, strip leading digits,
    placeholder for empty, **63-byte** (not char) truncation, collision de-dup, original↔
    normalized map kept.
  - `ColumnTypeInferrer` — infers bigint/double/boolean/date/timestamptz/text from the
    first 1000 non-null values, conservative (all must parse), `0/1` stays numeric, comma
    decimals are text under InvariantCulture.
  - `RawValueParser` / `PostgresValueConverter` — the one parse ruleset shared by inference
    and load, so they agree by construction.
- `IngestionService` orchestrates: normalise headers, sample a prefix, infer types, hand a
  typed plan and the re-openable source to the loader.
- `PostgresTableLoader` — creates the table with quoted identifiers
  (`NpgsqlCommandBuilder.QuoteIdentifier`), streams via binary COPY without buffering the
  payload, `ANALYZE`s after. If a value past the sample breaks the inferred type it widens
  that column to text and retries (bounded per offending column, logged, surfaced).
- Per-session schema: `app.sessions` bookkeeping created at startup by a resilient
  `DatabaseInitializer`; `PostgresSessionRepository` creates an isolated schema and grants
  the analyst role USAGE + default SELECT on it — the per-session grant of security layer 1.

Tests: identifier normalisation (Unicode, bytes, collisions), type inference (incl. 0/1,
overflow, mixed), value conversion, CSV + XLSX readers (minimal .xlsx generated in-test);
integration — CSV ingests with correct DDL types and the analyst can read the result, and a
value past the sample widens the column to text. 60 tests total, all green.

## Phase 4 — profiling

- Automatic statistical profile computed with pure SQL aggregates — no row leaves Postgres.
  Per-column null and distinct counts plus numeric min/max/mean/`stddev_samp` and
  `percentile_cont` quartiles come from a single scan; histograms use `width_bucket`
  (folding the max into the last bucket, single bucket for a constant column); duplicate
  rows and per-column top values are cheap follow-ups. Runs on the owner connection.
- `QualityFlagEvaluator` (pure, unit-tested) turns the statistics into flags that each name
  the cleaning operation that fixes them: all-null / constant → drop, mostly-null → fill,
  duplicate rows → deduplicate, values beyond 3×IQR → clip outliers, untrimmed text → trim.
- Column categories (numeric/boolean/temporal/text) are introspected from
  `information_schema`, so the profiler works on a freshly ingested table and on any cleaned
  version alike.

Tests: evaluator rules table-driven (incl. all-null vs mostly-null exclusivity, IQR fences,
text-only trim rule); integration profiles a real table and checks counts, quartiles, a
histogram that accounts for every non-null value, top values, duplicate detection, and the
derived flags. 71 tests total, all green.

## Phase 5 — cleaning workbench and version ledger

- Nine operations (drop, rename, change type, fill nulls, deduplicate, filter, trim, parse
  dates, clip outliers) modelled as a polymorphic `CleaningOperation` hierarchy in Domain.
- `CleaningSqlBuilder` (pure, unit-tested) turns an operation into a `CREATE TABLE AS
  SELECT` — never mutating in place. Identifiers via `NpgsqlCommandBuilder.QuoteIdentifier`;
  values as escaped, cast string literals so the SQL is literal and reproducible outside the
  app. Filters use an allowlisted operator set; dropping every column or naming an unknown
  column is rejected.
- `PostgresCleaningWorkbench` (also the `IVersionLedger`) records each version's parent,
  operation, params (JSON), exact SQL, and row/column counts in a per-session ledger. v1 is
  the ingested table. Revert moves the current pointer to an earlier version without
  deleting later ones. "Export pipeline as SQL" walks the lineage and emits replayable SQL.
  All on the trusted owner connection.
- Single-dataset-per-session lineage (deliberate simplification; multi-dataset sessions are
  future work, not built unasked).

Tests: SQL builder output asserted per operation (incl. quote-escaping and rejections);
integration proves an operation creates a new versioned table without touching the parent,
deduplicate reduces rows, revert keeps later versions, export emits each step's SQL, and —
the property that matters — the ledger's recorded SQL replayed reproduces the same table.
91 tests total, all green.

## Phase 6 — sanitiser and read-only executor

The security core. Model SQL is untrusted; four layers, all present.

- Layer 3, the sanitiser (`SqlSanitizer` + `SqlTokenizer`, pure, unit-tested first and
  hardest): strips markdown fences and prose preamble, requires the statement to start with
  SELECT or WITH, forbids write/DDL/dangerous keywords (incl. INTO for `SELECT INTO`, MERGE,
  and pg_read_file/pg_ls_dir/pg_sleep/dblink/lo_import/lo_export), and rejects stacked
  statements. It tokenises first, so a keyword inside a string (`WHERE status = 'set'`), a
  DROP in a comment, and a dropped keyword in a dollar-quoted block are all correctly
  ignored; nested block comments and `''` escapes are handled.
- Layers 2 and 4, the executor (`ReadOnlyQueryExecutor`): runs on the analyst pool only,
  inside `BEGIN ... READ ONLY` with `SET LOCAL search_path` pinned to the session schema and
  `statement_timeout` set, wraps the query to cap rows, fetches the true count only when the
  cap is hit, and rolls back after.
- Layer 1 proven independently: with the validator bypassed, DROP and INSERT still fail as
  the analyst role; statement_timeout fires on `pg_sleep(30)`; the cap reports the true total.

Tests: sanitiser table-driven across every case the brief lists; executor integration for
happy path, capped truncation with true count, DDL/DML blocked with the validator bypassed,
and statement_timeout. 129 tests total, all green.

Phases 3–6 now work end to end with hardcoded SQL, before the model appears.

## Phase 7 — Ollama client

The model appears, with exactly one job: question → one SQL query, whose output is untrusted
and goes straight to the sanitiser.

- `NlToSqlPromptBuilder` (pure, unit-tested): system prompt states "You write PostgreSQL 16
  SQL" and the single-query rule; the user prompt carries column names, types, four sample
  values per column, three sample rows, and the row count — the sample values (and their
  exact casing) are what stop a small model guessing 'Books' for 'books'.
- `OllamaClient` (typed HttpClient): `/api/generate` with temperature 0, stream false; a 404
  for a missing model is turned into a `ModelNotAvailableException` naming the exact
  `ollama pull` command and is never retried. Polly resilience handler retries only transient
  failures. Generous timeout (default 300s) because the first inference loads the model.
- `OllamaHealthCheck` hits `/api/tags`, tagged `ready`; reports Degraded (not Unhealthy) when
  the daemon or model is missing, so inference being down does not take the workbench out of
  rotation. Default model qwen2.5-coder:3b; 7b documented as the accuracy upgrade.
- `ISqlGenerator` is the seam integration tests replace with a fake, so CI never needs Ollama
  or downloads a model.

Tests: prompt builder (dialect, single-query rule, four samples / three rows caps, question);
Ollama client with a stub handler (response parsing, 404 → pull-command error, tag parsing).
136 tests total, all green.

## Phase 8 — design tokens and static layout shell

- Design plan written and critiqued in `docs/design-tokens.md` before any code. The plan is
  specific to this brief — plotting paper under blueprint ink, one instrument-teal accent,
  tabular mono numerals — and the critique caught my own drift toward the "broadsheet
  hairline rules" default and replaced those rules with the plotting-paper grid; it also
  checks off the cream/serif/terracotta and near-black/acid-green defaults as avoided.
- Token system in `wwwroot/css/tokens.css` (light + a deep slate-teal dark variant); all
  other CSS derives from it, no hardcoded hex elsewhere. Self-hosted IBM Plex Sans/Mono woff2
  vendored in `wwwroot/fonts` (OFL) — no CDN. Every number is tabular.
- Layout shell: header, the dataset title block, the schema ribbon (reusable
  `SchemaRibbon` + `DistributionStrip` components rendering the real `DatasetProfile` model,
  so phase 9 just swaps live data in), a quality-flags panel where each flag names its fix, a
  sample table, and the question box shell — all rendered from a fixture profile.

Tests: the host prerenders the home page and the shell (dataset name, ribbon column, quality
flags, question box) is present. 137 tests total, all green.

## Phase 9 — schema ribbon, answer cards, chart recommender

- `ChartRecommender` (pure, unit-tested): infers the chart from the result shape — temporal +
  numeric → line, categorical + numeric → sorted bar, two numerics → scatter, one numeric →
  histogram, a single value → large figure, everything else → table. Pie/donut/3D never
  appear. Postgres types map to chart kinds here too.
- `AnswerService` (Application) composes the whole path: dataset context → model → sanitiser
  → read-only executor → chart recommendation. A hallucinated column or a write attempt
  becomes a rejection written for the user, never a crash; the executor surfaces query errors
  as a `QueryExecutionException` so the Application layer stays off the database driver.
- `PostgresDatasetContextProvider` reads the model's prompt context (columns, four sample
  values each, three sample rows, row count) on the trusted owner connection.
- UI: the schema ribbon chips are clickable and insert the column into the question box; the
  `AnswerCard` is honest by construction — it always shows the generated SQL, the model, and
  the dataset version, and states the true row count when a result is capped.

Tests: recommender table-driven across every shape; answer service with fakes (accept,
sanitiser reject, execution-error rejection); and the full answer path end to end against
real Postgres with a fake generator (context → generate → sanitise → execute → chart), incl.
a hallucinated column and a refused write. 159 tests total, all green.

The ApexCharts chart *visual* pairs with the dashboard in phase 10; the recommender that
drives it is done here.

## Phase 10 — dashboard, pinning, report export

- `HtmlReportBuilder` (pure, unit-tested): renders a report as one self-contained HTML file —
  styles inline, no external font/script/stylesheet, opens the same offline anywhere. Every
  dynamic value is HTML-escaped. It carries the profile, the cleaning history (version
  ledger), and the pinned tiles, and prints an explicit "not directly comparable" banner when
  tiles were pinned against different dataset versions rather than mixing them silently.
- `DashboardState` (circuit-scoped): holds pinned tiles and knows when they span more than one
  dataset version. An answer card pins to it; the dashboard renders the tiles, flags a version
  mismatch, and exports the report via a local download script (no CDN).
- Every tile keeps its provenance (SQL, model, dataset version) and its result snapshot, so a
  pinned answer stays honest after the underlying data moves on.

Tests: report builder — self-contained (no http/script), includes profile + history + tile,
flags mixed versions, does not flag matched versions, escapes HTML. 164 tests total, all
green.

Deferred polish (phase 14): the ApexCharts *visual* for each tile. The chart type is chosen
by the recommender and every result already renders its accessible data table (the required
representation); the graphical mark is the remaining cosmetic layer.

## Phase 11 — API connector and SSRF guard

The most dangerous feature, so it gets its own exhaustive test suite.

- `PrivateIpClassifier` (pure): blocks loopback, RFC1918, link-local (incl. 169.254.169.254
  metadata), carrier-grade NAT, IPv6 link-local/unique-local/site-local/multicast, the
  unspecified address, and IPv4-mapped-IPv6 disguises; allows public v4/v6. Every category is
  a test case.
- `SsrfGuard` (`ISsrfGuard`): http/https only, resolves DNS, blocks if <em>any</em> resolved
  address is internal (validating the resolved IPs, not the hostname, defeats DNS rebinding).
  Logs the host, never the request headers.
- `SafeApiFetcher`: follows redirects manually, at most 3, revalidating every hop; requires a
  JSON content type; enforces the size cap while streaming. Its HttpClient disables
  auto-redirects and pins each connection to a validated address via a ConnectCallback, which
  re-checks at connect time and closes the rebinding TOCTOU window.
- `JsonTableReader` (pure) + `ApiDataSourceConnector`: flatten the API's JSON to a table and
  feed the same ingestion pipeline as a file (one cached fetch, no double API call).

Tests: classifier across every blocked/allowed category; guard (scheme rejection, internal
address rejection incl. localhost and the metadata IP, public allowed); fetcher (JSON parse,
non-JSON rejection, manual redirect with per-hop revalidation, redirect-limit, streaming size
cap); JSON reader; and the connector as a source reader. 209 tests total, all green.

## Phase 12 — external database connector

- Credentials as validated parts (`DatabaseCredentials`), never a raw connection string.
  `ConnectionStringFactory` builds the string with each provider's own builder
  (Npgsql/MySqlConnector/Microsoft.Data.Sqlite), so an injected `Ssl Mode=Disable` in a host
  part is escaped into one token rather than taking effect; TLS is requested by default and
  SQLite opens read-only. Credentials are not persisted.
- `ExternalDatabaseConnector` reads a table (Postgres, MySQL, or SQLite) over a common
  `DbDataReader`, rendering values to text so an external database ingests exactly like a CSV.
  It converges on the same `ISourceReader` as the file and API connectors. Schema-qualified
  names are quoted per part.
- `CredentialsDestructuringPolicy`: a Serilog policy that masks the password whenever a
  credentials object is logged — this app accepts user database passwords, so it is not
  secret-free and a stray `{@Credentials}` must never leak one.

Tests: connection-string factory (TLS default, injection neutralised, SQLite read-only,
required file path); the redaction policy proven end to end through a Serilog sink (password
never rendered); and the connector reading a real SQLite table as a source reader. 216 tests
total, all green.

## Phase 13 — Docker and Compose

- Multi-stage `Dockerfile`: the restore layer is cached by copying only the csproj + CPM
  files first; the app is published framework-dependent (architecture-neutral IL) so one
  build runs on the multi-arch linux/amd64 and linux/arm64 runtime images
  (`docker buildx --platform ...`); runs as the non-root `$APP_UID`; has a curl healthcheck on
  `/health/live`. Verified: the image builds end to end.
- `docker compose up` brings up four services: **postgres** (runs the role init script and
  a secret-free password setter, no host port), **ollama**, a one-shot **model-init** that
  pulls the model and exits 0, and **web**, which waits on postgres healthy, ollama healthy,
  and model-init `service_completed_successfully`.
- `docker-compose.gpu.yml` overlay reserves an NVIDIA GPU for Ollama. Documented: macOS
  cannot reach the Apple GPU from a container (CPU only), and `Ollama__BaseUrl` /
  `OLLAMA_BASE_URL` points the app at a host Ollama instead. Secrets come from a git-ignored
  `.env` (`.env.example` provided).

Verified: both compose files pass `docker compose config`; the web image builds. No app code
changed, so the 216-test suite stays green.

## Phase 14 — ADRs and polish

- Eight Architecture Decision Records in `docs/adr`, each stating context, decision, and cost:
  layered architecture enforced by test; the four-layer untrusted-SQL model; the tokenising
  sanitiser; the SSRF guard; versioned ETL (new table per operation); the FluentAssertions 7.x
  licence pin; inline-SVG strips with the tile chart visual deferred; and one-dataset-per-
  session.
- README quick-start for `docker compose up`, the GPU overlay, and the macOS host-Ollama note.
- Final check: Release build clean under warnings-as-errors; full suite green.

## Final state

216 tests green (186 unit, 3 architecture, 27 integration). The core loop — ingest → profile
→ clean (versioned) → ask in English → validate and run read-only → visualise → export report
— works end to end, with the four security layers, the SSRF guard, and credential redaction
all proven by tests. The web image builds and `docker compose up` brings up the whole stack
including the one-time model pull.

Known remaining work, all raised in ADRs rather than hidden: the Blazor-ApexCharts tile
visual (accessible tables already render; ADR 0007), a fully wired live upload→session→ask UI
flow (the components and services exist and are tested; the demo page is fixture-fed), and
multi-dataset sessions (ADR 0008).
