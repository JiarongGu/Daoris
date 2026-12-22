# 87. Returning to a conversation

A person who follows work among agents can leave a draft to look at a partner's
conversation, inspect a setting and go back to the same words. Older conversations
can leave the everyday list and stay findable.

The desktop already has one list, one search field, an OPEN that restores reading
positions and a stream for session preferences. The desktop reference suggested
back and forward, a quick search affordance and an archive. The shell can offer
those interactions directly with these existing pieces.

- The Store remembers the sequence of places actually opened in this window.
  Back and Forward (Alt+Left and Alt+Right) open the place with today's facts and
  the same reading anchor as a sidebar visit. The cursor moves when the current
  request succeeds. A refusal can be retried. Refresh, replay, more rows and
  superseded requests create no visits. Visiting another place from the middle
  replaces the forward path. A restart opens the last selection.
- Archive and Unarchive use keyed navigation presses. The fold changes one
  preference on the same header. Pins, group, name, unread position, recency and
  the work itself survive. An archived session appears once, in the collapsed
  archive at the end of the list. Search opens matching groups. While the person
  has an outstanding decision the row appears under Needs you instead, even if
  pinned or grouped. A chat at rest can wait for a message in the archive.
  Notification preferences still govern the caption.
- The sidebar keeps the title and time above a preview. Agent and state share the
  last line. The title bar opens the same search field as Ctrl+K. Search and
  session options work from the narrow drawer and from the full sidebar.

A conversation can start with material alone. The composer and the task form use
the same UTF-8 reader, selection by name and draft. Pick a file, drop it or paste
it. Conversation starts and messages carry the named text in the same format as
task assignments. The task board continues to track revisions. Replacing a
selection or sending a separate excerpt leaves the current draft with its owner.
A real two-turn conversation read a different random code from each of a list
and a CSV. After a host restart both files and replies survived, the session was
still pinned and archived, and Unarchive kept the pin. The reported model on
both turns was Opus 5.6. The turn records did not report an effort.

[Navigation tests](../../tests/Daoris.Views.Tests/NavigationTests.cs) replay a named,
pinned session through archive and restoration. [Window tests](../../src/Daoris.Page/window.test.ts)
exercise a failed and retried visit and archived work that needs the person.
The [navigation gallery](../../src/Daoris.Page/src/gallery/interactions.ts) uses
the actual buttons and keyboard in both languages and in the drawer.
