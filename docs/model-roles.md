# Model roles: who does what in this project, now

This project's own cast: which model and effort takes each kind of work in the rebuild (D4), read by whoever dispatches
in place of fixed names. It binds no agent and is no Daoris rule (D39): what binds an agent is its role's setting. It
holds what a maker suits and how its program behaves, in the steward's words, and never the person's own words or an
account's facts. Change it when a slice's measurements or a new model version say so, and date the change. The roles
before the rebuild, with their evidence, are in the reference area's copy of this file.

Reviewed **2026-12-19**. The rebuilt host (`Daoris.Rebuild.slnx`) drives the Claude and Codex programs (`Daoris.Driver.Claude`, `Daoris.Driver.Codex`).

| Role | Model | What it does |
|---|---|---|
| Steward | Claude Opus 5.5 | Plans the slices, writes the notes and decisions, reviews closely, lands |
| Builder | Claude Sonnet 5.5, in a worktree | Builds one slice from its note, tests first, hands back with its proof |
| Second reviewer | Claude Sonnet 5.5, by lens | A wide read (design, effects beyond the change) or a close one (details, edge cases, tests) |
| Global view | Claude Fable 5.2 | The roadmap's draft, whole-product passes, a foundation's design from its purpose; never a slice review |
| Another family | the model the role's setting names, on Codex | A second maker in a brainstorm, a design, a second opinion or a reading, where its room allows; the model is the role's setting |

A reading avoids the author's family first, then the earlier reader's; when no ready family avoids both, it runs in
another session and reports a fall-back (D35, note 49, `Review.Fallback`). A foundational design is written by two
makers of different families from the purpose alone, then compared with the code
(`.claude/skills/fresh-design-pass/SKILL.md`). A slice lands after two reviews, a wide and a close one, each by a maker
other than the author's where one is ready, and by two such makers where two are.
