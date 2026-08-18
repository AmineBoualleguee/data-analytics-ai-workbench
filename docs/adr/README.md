# Architecture Decision Records

Short records of the decisions that shaped DataWorkbench and would otherwise be
reverse-engineered from the code. Each states the context, the decision, and what it costs.

| # | Decision |
|---|----------|
| [0001](0001-layered-architecture-enforced-by-test.md) | Layered architecture, enforced by a test |
| [0002](0002-untrusted-model-sql-four-layers.md) | Model SQL is untrusted; four independent defence layers |
| [0003](0003-tokenising-sql-sanitiser.md) | The SQL sanitiser tokenises before it validates |
| [0004](0004-ssrf-guard-resolve-then-validate.md) | SSRF guard resolves DNS, validates IPs, and pins the connection |
| [0005](0005-versioned-etl-new-table-per-operation.md) | Every cleaning operation creates a new table |
| [0006](0006-fluentassertions-pinned-to-7x.md) | FluentAssertions pinned to the 7.x Apache-2.0 line |
| [0007](0007-charts-inline-svg-and-deferral.md) | Distribution strips are inline SVG; the tile chart visual is deferred |
| [0008](0008-single-dataset-per-session.md) | One dataset lineage per session (for now) |
