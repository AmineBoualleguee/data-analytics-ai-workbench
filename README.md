# DataWorkbench

A self-hosted data analytics workbench. Connect a data source, and the app ingests and
profiles it, lets you clean it through a versioned ETL workbench, query it in plain English,
visualise the results, and export a self-contained report.

The AI model has exactly one job: turn a question into a single SQL query. The application
validates and executes that SQL itself. **The model never touches the data, never gets tool
access, and its output is treated as untrusted input from an anonymous user.**

## Stack

- ASP.NET Core (.NET 10) + Blazor Server
- PostgreSQL via Npgsql, raw SQL, no ORM
- Ollama for local inference (default `qwen2.5-coder:3b`)
- Blazor-ApexCharts (MIT) for charts, vendored — no CDN
- CsvHelper, ExcelDataReader for ingestion
- Serilog for logging
- xUnit + FluentAssertions + Testcontainers for tests
- Docker Compose for the whole stack, including a one-shot model pull

## Layering

```
Domain  <-  Application  <-  Infrastructure  <-  Web
```

Each layer references only the layers to its left. This is enforced by
`DataWorkbench.ArchitectureTests`, not by convention.

- **Domain** — entities, value objects, domain rules. No dependencies.
- **Application** — use cases and the interfaces (ports) they need.
- **Infrastructure** — Postgres, Ollama, file parsing, the SSRF guard: concrete adapters.
- **Web** — Blazor Server UI and composition root.

## Running

```bash
cp .env.example .env   # set the three passwords
docker compose up      # postgres + ollama + one-shot model pull + web
```

The web UI is then on `http://localhost:8080`. The first run pulls the model once; after
that the stack works fully offline. For an NVIDIA GPU, add the overlay:

```bash
docker compose -f docker-compose.yml -f docker-compose.gpu.yml up
```

On macOS a containerised Ollama is CPU-only (it cannot reach the Apple GPU); run Ollama on
the host and set `OLLAMA_BASE_URL=http://host.docker.internal:11434` in `.env` instead.

## Running the tests

```bash
dotnet test DataWorkbench.slnx
```

The suite needs a Docker daemon for the Testcontainers-backed integration tests. It never
needs Ollama: integration tests use a fake SQL generator.

## Hard constraints

- No API keys, no paid services, no hosted inference. Ollama only.
- Works fully offline once the model is pulled: self-hosted fonts, vendored chart JS, no CDN.
- One `docker compose up` brings up the whole stack.
- No paid or trial-licensed component libraries. (FluentAssertions is pinned to the 7.x
  Apache-2.0 line; see `docs/adr`.)


## Build progress

See [docs/PROGRESS.md](docs/PROGRESS.md).
