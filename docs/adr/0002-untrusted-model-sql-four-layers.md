# 0002 — Model SQL is untrusted; four independent defence layers

## Context

The model's one job is to turn a question into a SQL query. Its output must be treated as
untrusted input from an anonymous user: a prompt-injected or simply wrong model can emit
anything. A single check is one bug away from a breach.

## Decision

Four layers, each of which must hold on its own:

1. **A least-privilege role.** `analyst_ro` is `NOSUPERUSER NOCREATEDB NOCREATEROLE`, granted
   nothing by default, given `USAGE + SELECT` on one session schema at query time.
   `default_transaction_read_only`, `statement_timeout`, and `lock_timeout` are set at the
   role level. `PUBLIC` is stripped of schema and database privileges. The query path uses a
   separate connection pool from the owner and never holds the owner connection.
2. **A read-only transaction.** Every query runs in `BEGIN ... READ ONLY` with
   `SET LOCAL search_path` pinned to the session schema, and is rolled back after.
3. **Allowlist validation.** The sanitiser requires `SELECT`/`WITH`, forbids write/DDL and
   dangerous functions, and rejects stacked statements (see ADR 0003).
4. **Resource bounds.** Row cap by wrapping the query, statement timeout, bounded pools.

Layer 1 is proven independently by a test that calls the executor path with the validator
bypassed and asserts `DROP` and `INSERT` still fail, and that `statement_timeout` fires.

## Consequences

- Defence in depth: the sanitiser can be wrong and the database still refuses the damage.
- Two roles, two pools, two connection strings to configure and keep straight — worth it.
- The read path cannot see other sessions' schemas or the owner's objects, by construction.
