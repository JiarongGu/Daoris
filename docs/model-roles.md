# Model roles — which model does what, now

A living reference: which model and effort takes each kind of work in the rebuild (D379), read by the dispatch in place of
fixed names. Change it when a slice's measurements or a new model version say so, and date the change. The roles before the
rebuild, with their evidence, are in the reference area's copy of this file.

Reviewed **2026-12-01**.

| Role | Model | What it does |
|---|---|---|
| Steward | Claude Opus 5.5 | Plans the slices, writes the notes and decisions, reviews closely, lands |
| Builder | Claude Sonnet 5.5, in a worktree | Builds one slice from its note, tests first, hands back with its proof |
| Second reviewer | Claude Sonnet 5.5, by lens | A wide read (design, effects beyond the change) or a close one (details, edge cases, tests) |
| Global view | Claude Fable 5.2 | The roadmap's draft, whole-product passes, a foundation's design from its purpose; never a slice review |
| Another family | Codex (`gpt-6.2-sol`) | A second maker in a brainstorm, an optional second opinion; its spend is capped low, so it never carries a slice |

A foundational design is written by two makers of different families from the purpose alone, then compared with the code
(`.claude/skills/fresh-design-pass/SKILL.md`). A slice lands after two reviews, a wide and a close one, by different makers where
two are ready.
