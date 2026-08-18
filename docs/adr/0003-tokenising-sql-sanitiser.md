# 0003 — The SQL sanitiser tokenises before it validates

## Context

The allowlist validator must reject writes, DDL, dangerous functions, and stacked statements
in the model's output. A naive regex over the raw text is both too strict and too loose: it
rejects a legitimate `WHERE status = 'set'` (the word `set` inside a string) and it can be
fooled by a keyword hidden in a comment or a dollar-quoted block.

## Decision

Tokenise first. `SqlTokenizer` splits the text into code, single-quoted strings (with `''`
escapes), dollar-quoted strings, and line/nested-block comments. `SqlSanitizer` then:

- strips markdown fences and prose preamble;
- requires the statement to start with `SELECT` or `WITH`;
- scans **only code segments** for forbidden keywords (INSERT/UPDATE/DELETE/DROP/CREATE/
  ALTER/GRANT/REVOKE/COPY/TRUNCATE/CALL/DO/SET/RESET/VACUUM/ANALYZE/EXPLAIN/INTO/MERGE) and
  functions (pg_read_file/pg_ls_dir/pg_sleep/dblink/lo_import/lo_export);
- counts **code** semicolons to reject stacked statements while allowing one trailing `;`.

A keyword inside a string or comment is therefore ignored; a real one is caught.

## Consequences

- The classic `status = 'set'` case passes, and `DROP` in a comment or dollar-quoted block is
  correctly ignored — all covered by table-driven tests.
- The tokeniser is a small amount of hand-written parsing to maintain, but it is pure and
  exhaustively tested, and it is the reason layer 3 is neither brittle nor bypassable by
  quoting tricks.
- This is one layer of four (ADR 0002); it does not stand alone.
