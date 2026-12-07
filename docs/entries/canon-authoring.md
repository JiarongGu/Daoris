---
name: canon-authoring
when: you change `canon/` (the rules, or an entry the doctrine command installs into every repository)
---
# Authoring the canon

The canon installs into repositories you have never seen. A rule written while looking at one repository reads well there
and becomes noise everywhere else; an ignored rule still costs context on every session.

- **The rules** (`canon/rules.md`) are the always-read block: about ten, at most 350 words in the block. A rule binds only
  if it is there. Add one only for what a session cannot derive and gets expensively wrong.
- **An entry** (`canon/entries/<name>.md`) says how to do one rare thing that goes wrong when improvised: at most 60 lines,
  front matter `name` and `when` (the moment it applies, phrased to follow "When"). Cut to the procedure and the reason.
- **State the principle and the reason; leave the mechanism to the adopter.** Name no command, folder or product concept
  that only one repository has. Where a mechanism must be named, say what to do without it in the same sentence.
- **Nothing about this product's internals, and no general engineering advice** a session already knows.
- A stack's guidance lives beside the code it governs, not in the canon.
- After a change run `daoris apply` here and commit what it writes (the block in `AGENTS.md`, `.claude/skills/`,
  `daoris.lock`); the examples' test in `tests/Daoris.Doctrine.Tests` adopts the canon through the same command.
