---
name: canon-authoring
when: you change `canon/` (an entry the doctrine command installs into every repository that applies it)
---
# Authoring the canon

The canon installs into repositories you have never seen. It holds entries, help an agent reads when its moment comes,
and no rules: Daoris gives none (D39). What binds an agent is its role's setting and the line's requirements in the
repository's `daoris.json`; a repository's own way of working is its authored brief, outside the block.

- **`canon/rules.md` stays empty.** `apply` writes a Rules heading only while it holds rules. A sentence that would bind
  every repository belongs in the brief of the repository that wants it, in a check that repository registers, or in a
  role's setting.
- **An entry** (`canon/entries/<name>.md`) says how to do one rare thing that goes wrong when improvised: at most 60 lines,
  front matter `name` and `when` (the moment it applies, phrased to follow "When"). Cut to the procedure and the reason.
- **State the principle and the reason; leave the mechanism to the adopter.** Name no command, folder or product concept
  that only one repository has. Where a mechanism must be named, say what to do without it in the same sentence.
- **Nothing about this product's internals, and no general engineering advice** a session already knows.
- A stack's guidance lives beside the code it governs, not in the canon.
- After a change run `daoris apply` here and commit what it writes (the block in `AGENTS.md`, `.claude/skills/`,
  `daoris.lock`); the examples' test in `tests/Daoris.Doctrine.Tests` adopts the canon through the same command.
