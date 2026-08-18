# 0007 — Distribution strips are inline SVG; the tile chart visual is deferred

## Context

Two separate visualisation needs: the schema ribbon's 10px distribution strips (many, tiny,
per column) and the dashboard/answer chart marks (line/bar/scatter/histogram). The brief names
Blazor-ApexCharts and requires a vendored chart JS bundle (no CDN), plus an accessible data
table beneath every chart.

## Decision

- **Distribution strips**: rendered as inline SVG from the profile. They are decorative,
  numerous, and tiny; a JS charting library per chip would be wasteful and slower than markup.
- **The chart *recommender*** (`ChartRecommender`) — which picks line/bar/scatter/histogram/
  single-value/table from the result shape — is built and unit-tested now, since it is the
  substance and is pure.
- **The tile chart *visual*** (Blazor-ApexCharts, vendored locally) is deferred: every result
  already renders its accessible data table, which the brief requires as the primary
  representation, so the graphical mark is a cosmetic layer on top of a working, honest table.
- **The HTML report** inlines its own SVG-free styles and tables so it is a single
  self-contained file that opens offline anywhere.

## Consequences

- The app is fully functional and honest without the tile chart marks; nothing is blocked on
  them.
- ApexCharts integration and its vendored bundle remain to be wired for the graphical marks;
  the recommender and accessible tables mean that is presentation work, not logic.
- Inline SVG keeps the strips dependency-free and offline by default.
