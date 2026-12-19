# Window harvest

> **History (2026-12-19).** A lesson recorded from the previous window, whose code is not in the solution. Current truth: [note 46](46-thin-window.md).

## Linking a session to its delivery run (RUNJOIN1)

The session panel in Views found a line's delivery run by matching the run's title to the line's quest id.
Changing the displayed title could break the link. The original proposal had the line row name its run explicitly.
Later, the landing row carried the session id in `Subject`, so the panel could join the rows by id even when their
titles changed.

See `8be981e:TASKS.md` and compare `src/Daoris.Views/Places.cs` at `8be981e` and `abf13f2`.
