# 0005 — Every cleaning operation creates a new table

## Context

The cleaning workbench applies operations (drop, rename, change type, fill nulls, dedupe,
filter, trim, parse dates, clip outliers). Mutating a table in place is destructive and
unauditable: you cannot revert, compare, or reproduce what was done.

## Decision

Every operation is a `CREATE TABLE AS SELECT` producing a new version (`dataset`, then
`dataset_v2`, `dataset_v3`, …); nothing is mutated in place. A per-session ledger records each
version's parent, operation, params (JSON), the **exact SQL** that built it, and its row and
column counts. Reverting moves a "current" pointer to an earlier version; later versions are
kept, not deleted. "Export pipeline as SQL" walks the lineage into a replayable script.

The SQL is built by a pure `CleaningSqlBuilder` (identifiers via
`NpgsqlCommandBuilder.QuoteIdentifier`, values as escaped cast literals) so it is literal and
reproducible, and it runs on the trusted owner connection.

## Consequences

- Full auditability and trivial revert; a test proves the recorded SQL, replayed, reproduces
  the same table.
- Storage grows with each version. Acceptable: sessions are ephemeral and dropped past a TTL.
- The pipeline is reproducible outside the app, which is the point of recording exact SQL.
