# 0008 — One dataset lineage per session (for now)

## Context

A session owns an isolated schema. A session could, in principle, hold several ingested
datasets, each with its own cleaning lineage. Supporting that means keying the version ledger
and the UI by a dataset id and letting the user switch between datasets.

## Decision

For now, one dataset lineage per session. `InitializeAsync` registers the ingested table as
version 1 only if the ledger is empty; the workbench operates on that one lineage. This keeps
the ledger, the ribbon, and the UI state simple while the core loop (ingest → profile → clean
→ ask → visualise → report) is proven end to end.

## Consequences

- Simpler state and a simpler UI; the common case (analyse one dataset) is unaffected.
- Ingesting a second dataset into the same session is not supported yet. This is a deliberate
  simplification, not an oversight — raised here rather than built unasked, per the brief's
  guidance on out-of-scope work. Multi-dataset sessions are a clean extension: add a dataset
  id to the ledger key and a dataset switcher.
