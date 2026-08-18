# 0001 — Layered architecture, enforced by a test

## Context

The app has clear seams: domain rules, use cases, adapters (Postgres, Ollama, file/API/DB
connectors), and a Blazor UI. Left as convention, layer boundaries erode — an accidental
`using` from Domain into Infrastructure compiles fine and is only caught in review, if at all.

## Decision

Four projects, `Domain <- Application <- Infrastructure <- Web`, each referencing only the
layers to its left. The rule is asserted by `DataWorkbench.ArchitectureTests` using
NetArchTest: Domain depends on no other layer, Application not on Infrastructure or Web, and
Infrastructure not on Web. Domain holds pure logic (identifier normalisation, type inference,
the SQL sanitiser, the chart recommender, the IP classifier); Application holds ports and
orchestration; Infrastructure holds the concrete adapters; Web is the composition root.

## Consequences

- A boundary violation fails the build, not a reviewer's attention.
- The pure logic — the parts most worth testing — has no infrastructure dependency and is
  unit-tested directly and fast.
- Some indirection: adapters sit behind ports (e.g. `ISqlGenerator`, `IReadOnlyQueryExecutor`),
  which is exactly what lets the integration tests swap a fake model in and never need Ollama.
