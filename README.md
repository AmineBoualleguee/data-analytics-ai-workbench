<div align="center">

<img src="https://capsule-render.vercel.app/api?type=rect&color=0:2E1065,100:7C3AED&height=110&section=header&text=DataWorkbench&fontSize=34&fontColor=EAF1F8&fontAlignY=55" width="100%"/>

A self-hosted data analytics workbench — ingest, profile, clean, query in plain English, visualise, and export

<br>

![.NET](https://img.shields.io/badge/.NET%2010-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![Blazor](https://img.shields.io/badge/Blazor%20Server-5C2D91?style=flat-square&logo=blazor&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-336791?style=flat-square&logo=postgresql&logoColor=white)
![Ollama](https://img.shields.io/badge/Ollama-1A1A1A?style=flat-square&logo=ollama&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-2496ED?style=flat-square&logo=docker&logoColor=white)
![xUnit](https://img.shields.io/badge/xUnit-1E8A5F?style=flat-square&logo=dotnet&logoColor=white)
![Serilog](https://img.shields.io/badge/Serilog-A1272D?style=flat-square&logoColor=white)

</div>

<br>

Connect a data source, and the app ingests and profiles it, lets you clean it through a versioned ETL workbench, query it in plain English, visualise the results, and export a self-contained report.

> The AI model has exactly one job: turn a question into a single SQL query. The application validates and executes that SQL itself. **The model never touches the data, never gets tool access, and its output is treated as untrusted input from an anonymous user.**

## Contents

- [Stack](#stack)
- [Layering](#layering)
- [Running](#running)
- [Running the tests](#running-the-tests)
- [Hard constraints](#hard-constraints)
- [Build progress](#build-progress)

<img src="https://img.shields.io/badge/-7C3AED?style=flat-square" height="3" width="100%"/>

## Stack

| Concern | Choice |
|---|---|
| Application | ASP.NET Core (.NET 10) + Blazor Server |
| Database | PostgreSQL via Npgsql — raw SQL, no ORM |
| Inference | Ollama for local inference (default `qwen2.5-coder:3b`) |
| Charts | Blazor-ApexCharts (MIT), vendored — no CDN |
| Ingestion | CsvHelper, ExcelDataReader |
| Logging | Serilog |
| Testing | xUnit, FluentAssertions, Testcontainers |
| Packaging | Docker Compose for the whole stack, including a one-shot model pull |

<img src="https://img.shields.io/badge/-7C3AED?style=flat-square" height="3" width="100%"/>

## Layering

```mermaid
flowchart LR
    Domain[Domain] --> Application[Application]
    Application --> Infrastructure[Infrastructure]
    Infrastructure --> Web[Web]
```

Each layer references only the layers to its left. This is enforced by `DataWorkbench.ArchitectureTests`, not by convention.

| Layer | Responsibility |
|---|---|
| **Domain** | Entities, value objects, domain rules. No dependencies. |
| **Application** | Use cases and the interfaces (ports) they need. |
| **Infrastructure** | Postgres, Ollama, file parsing, the SSRF guard — concrete adapters. |
| **Web** | Blazor Server UI and composition root. |

<img src="https://img.shields.io/badge/-7C3AED?style=flat-square" height="3" width="100%"/>

## Running

```bash
cp .env.example .env   # set the three passwords
docker compose up      # postgres + ollama + one-shot model pull + web
```

The web UI is then on <http://localhost:8080>. The first run pulls the model once; after that the stack works fully offline.

For an NVIDIA GPU, add the overlay:

```bash
docker compose -f docker-compose.yml -f docker-compose.gpu.yml up
```

On macOS a containerised Ollama is CPU-only (it cannot reach the Apple GPU); run Ollama on the host and set `OLLAMA_BASE_URL=http://host.docker.internal:11434` in `.env` instead.

<img src="https://img.shields.io/badge/-7C3AED?style=flat-square" height="3" width="100%"/>

## Running the tests

```bash
dotnet test DataWorkbench.slnx
```

The suite needs a Docker daemon for the Testcontainers-backed integration tests. It never needs Ollama: integration tests use a fake SQL generator.

<img src="https://img.shields.io/badge/-7C3AED?style=flat-square" height="3" width="100%"/>

## Hard constraints

- No API keys, no paid services, no hosted inference. Ollama only.
- Works fully offline once the model is pulled: self-hosted fonts, vendored chart JS, no CDN.
- One `docker compose up` brings up the whole stack.
- No paid or trial-licensed component libraries. (FluentAssertions is pinned to the 7.x Apache-2.0 line; see `docs/adr`.)

<img src="https://img.shields.io/badge/-7C3AED?style=flat-square" height="3" width="100%"/>

## Build progress

See [docs/PROGRESS.md](docs/PROGRESS.md).

<br>

<div align="center">

<img src="https://capsule-render.vercel.app/api?type=waving&color=0:7C3AED,100:2E1065&height=100&section=footer&text=Thank%20you&fontSize=22&fontColor=EAF1F8&fontAlignY=70&animation=fadeIn"/>

</div>