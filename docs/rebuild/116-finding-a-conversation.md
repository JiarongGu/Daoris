# 116. Finding a conversation

The list at the left is where a person with several projects spends the moments between pieces of work. It
should say what needs them, hold many conversations without becoming long, and take the usual acts in one move.
Claude's desktop groups sessions by project, folds a project and shows its acts under the pointer. This list
does the same with what [the component](../../src/Daoris.UI/src/conversation/SESSIONS.md) already had.

## What the list does

- **One edge.** State marks and project folders share a gutter, so a project's name and the titles under it
  begin at the same place. The headings of days are quiet words. The search is a button in the one line over the list ([187](187-session-list.md)).
- **Projects.** A project is a line that folds. Under the pointer its folder shows which way it turns. Folded,
  it gives its count and the strongest state inside. Open, it shows six conversations, and fewer of a quiet one where several
  projects are under way. One that waits, runs, is unread, is on screen or holds words that were not sent is never among
  those left out.
- **Names.** Two projects that end in the same word take the folder above into their names. Until now they
  shared one heading, and its plus began work in the first of them. Conversations without a project stand last, under
  the assistant. A project without conversations has a line too ([134](134-projects-at-the-left.md)).
- **Away from its project.** Pinned, in a section, by time or in the archive, a row says its project or its project
  and room under the title. Five weekly reports in the archive are told apart there. Under its project it says nothing of it.
- **From elsewhere.** A part that another conversation handed out says first how it stands and then whose request it is.
  Done, it keeps a small mark for that, with the words under the pointer.
- **Looking for a place.** The search finds projects and rooms by name, above the conversations and with no work in them too.
  One leads to its line in the list, open, and its plus begins there. By time or by role the list narrows to it instead.
  Enter takes the marked line: a place called just what was typed, or the first conversation.
- **Back from a search.** What is found is read from the top. Cleared, the list stands where it was left, or at the
  conversation that was opened from it.
- **Acts.** A row offers archiving and its menu under the pointer. One that runs or waits keeps only the menu.
  The title gives way to them only while they are there.
- **Room.** Minutes are written short. Under *Yesterday* a row says the hour. A list narrower than about 250
  pixels leaves the time out before it cuts the title further.
- **Keys.** The arrows also stop at headings. Left goes from a row to its heading and folds it, right opens it
  or goes on to the acts. While the search is typed in, the row that Enter opens is marked.

The search over everything (Ctrl+K) puts what was put away after the rest and orders each by when it [last moved](91-history.md#one-list-one-search), parts at other
projects included. It offers registered projects before any work, and a workspace under the name the host searches it by.
Orca's jump palette finds projects as well and leads to their heading in its sidebar. Its thread rows name project and
workspace in a second line. Both were taken as behaviour, none of the code.

## What is kept

The host keeps the grouping, pins and sections, as before. [look](../../src/Daoris.Page/src/core/look.ts) keeps
the folds, the order, the chosen projects and the empty sections on this computer. They used to end with the
window. The state filter still does: yesterday's look at what was unread would hide today's work.

## Evidence

[sessions.test](../../src/Daoris.Page/sessions.test.ts) covers the names, what survives a restart, what the cut
leaves in sight, which rows can be archived in one press, how the time is written, which places a search finds and which
rows say where they belong. Hover, narrow widths and
the keys need the window run.
