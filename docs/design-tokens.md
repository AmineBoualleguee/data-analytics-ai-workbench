# Design system — DataWorkbench

This is an instrument, not a marketing dashboard. The reference points are a printed
statistical report, engineering plotting paper, and a laboratory notebook: quiet, dense,
legible, and honest about uncertainty. Every CSS value in the app derives from a token
defined here. No hardcoded hex anywhere else.

## The plan

**Metaphor: plotting paper under blueprint ink.** The page background is the faint cool
grid of engineering graph paper. Data sits on that grid like a plotted measurement. The
chrome recedes so the data — and the schema ribbon — carries the page.

**Colour.** A cool, desaturated green-grey "paper", blueprint-graphite "ink" (never pure
black), and a single restrained instrument-teal signal accent. Semantic good/warn/bad are
muted, not traffic-light bright. Data marks use the Okabe–Ito colour-blind-safe palette —
the data is allowed to be the most colourful thing on the screen because it is the point;
everything else is quiet.

**Type.** IBM Plex Sans for prose and labels; IBM Plex Mono for every number, column name,
type glyph and SQL fragment. Both self-hosted as woff2 (`wwwroot/fonts`), no CDN. Numerals
are tabular everywhere — mono is tabular by construction, and Plex Sans numbers get
`font-variant-numeric: tabular-nums` — so figures in a column line up digit for digit.

**Layout.** Dense and tabular. Structure comes from the plotting-paper grid and small tonal
shifts between surfaces, not from a lattice of hairline rules. A small 3px radius softens
panels and chips just enough to read as machined, not printed.

**Motion.** Near none. Distribution strips animate once on first paint and when a cleaning
op changes them (so the change is visible in the data); charts animate on first paint only.
All of it is disabled under `prefers-reduced-motion`.

**Signature — the schema ribbon.** Under the dataset name, one chip per column: name in
mono, a type glyph, and a 10px inline distribution strip drawn from the profile. It is the
one ornamental element, and its ornament is the data itself. (Built in phase 9.)

## The critique

Before building I checked the plan against the AI-design defaults the brief calls out, and
against the generic-dashboard tells that appear regardless of subject.

- **"Cream background, high-contrast serif, terracotta accent."** Avoided: the paper is a
  cool green-grey (not cream), the type is sans + mono (no serif), the accent is instrument
  teal (not terracotta).
- **"Near-black with a single acid-green accent."** Avoided: the primary theme is light
  plotting-paper. The optional dark variant is a deep desaturated slate-teal ("blueprint at
  night"), explicitly not near-black, and the accent is the same muted teal, not acid-green.
- **"Broadsheet layout with hairline rules and zero radius."** This one I nearly walked
  into. My first instinct laid thin rules between every section — that is the broadsheet
  tell. **Changed:** section separation now comes from the plotting-paper grid background and
  a small tonal step between `--paper` and `--panel`; borders are reserved for places where a
  line actually encodes structure (table cells, ribbon chips, the value axis). And the radius
  is a deliberate 3px, not 0.
- **Generic dashboard tells** — gradient KPI cards, drop shadows on data, pill buttons,
  emoji, a rainbow of accent colours. Removed on sight: panels are flat, data marks cast no
  shadow and carry no gradient, buttons are rectangular with the 3px radius, there is exactly
  one accent, and colour on data marks is Okabe–Ito (checked for deuteranopia separation)
  with the tail grouped as a neutral "Other".

What I kept because it is specific to *this* brief rather than a default: the plotting-paper
grid, tabular mono numerals on every figure, and treating the schema ribbon's distribution
strips as the primary ornament.

## Tokens

Defined in `wwwroot/css/tokens.css` as custom properties on `:root` (light) with a
`prefers-color-scheme: dark` override. Names are stable; values may be tuned.

### Colour — surfaces and ink

| Token | Light | Meaning |
|-------|-------|---------|
| `--paper` | `hsl(155 14% 95%)` | page background (graph paper) |
| `--paper-grid` | `hsl(155 16% 88%)` | faint plotting grid line |
| `--panel` | `hsl(150 20% 98%)` | raised surface (cards, tables) |
| `--panel-sunk` | `hsl(155 14% 92%)` | inset surface (wells, inputs) |
| `--ink` | `hsl(200 24% 16%)` | primary text (blueprint graphite) |
| `--ink-muted` | `hsl(200 12% 38%)` | secondary text |
| `--ink-faint` | `hsl(200 10% 56%)` | tertiary text, axis labels |
| `--line` | `hsl(160 12% 82%)` | default border |
| `--line-strong` | `hsl(200 14% 66%)` | emphasised border, axes |

### Colour — accent and semantics

| Token | Light | Meaning |
|-------|-------|---------|
| `--accent` | `hsl(184 46% 32%)` | the one signal colour (teal) |
| `--accent-ink` | `hsl(184 60% 96%)` | text on accent |
| `--accent-wash` | `hsl(184 38% 90%)` | accent tint for selection |
| `--good` | `hsl(158 42% 32%)` | ok / passed |
| `--warn` | `hsl(38 58% 40%)` | quality flag / caution |
| `--bad` | `hsl(2 56% 46%)` | error / failed |
| `--focus` | `hsl(184 70% 40%)` | focus ring |

### Colour — data marks (Okabe–Ito, deuteranopia-safe)

`--cat-1 #0072B2` · `--cat-2 #E69F00` · `--cat-3 #009E73` · `--cat-4 #CC79A7` ·
`--cat-5 #56B4E9` · `--cat-6 #D55E00` · `--cat-other #8C8C8C`. Meaning is never encoded by
colour alone; series are direct-labelled at four or fewer, and the palette tail collapses
into `--cat-other`.

### Type

`--font-sans: "IBM Plex Sans", system-ui, sans-serif` ·
`--font-mono: "IBM Plex Mono", ui-monospace, monospace`.
Sizes (dense): `--fs-100 11px` · `--fs-200 12.5px` · `--fs-300 14px` (base) · `--fs-400 16px`
· `--fs-500 20px` · `--fs-600 26px` (single-figure). Weights `--fw-normal 400` ·
`--fw-medium 500` · `--fw-semibold 600`. Line heights `--lh-tight 1.2` · `--lh-normal 1.5`.

### Space, radius, border, motion

Space on a 4px base: `--sp-1 4px` … `--sp-6 32px`. Radius `--radius 3px` · `--radius-sm 2px`.
Border `--bw 1px`. Motion `--motion 120ms ease-out`, suppressed under
`prefers-reduced-motion`.
