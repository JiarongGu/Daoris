# Changelog

All notable changes to Daoris are recorded here. Entries are written under `## Unreleased` and stamped
with the version and date at release.

Changes before the rebuild ([D4](docs/decisions/D4.md)) are in the reference area's copy of this file (`local/reference/CHANGELOG.md`).

## Unreleased

- Opening Daoris no longer makes finished conversations look as if something new had happened in them. They keep their time and their
  place in the list until somebody says something, a question comes up or work fails or is cut off.
- A Claude agent that was cut off in the first seconds of its work goes on when Daoris opens again. Before, it could
  fail and its work come back as abandoned.
- A role that can give work to others can also change or stop what it gave out, under the same choice: allowed, asked first or
  refused. Tell the coordinator that a date has moved and it passes that on to whoever is at work. Settings shows
  that these two follow *Assign work* and where that was set, and each can still be set by itself. Starter roles already in your
  settings have both written on them. Reset those rows to have them follow.
- A gallery run whose Edge is brought down says so and leaves the open frames undone. It used to report that their pages did not open.
- Words that a dictation or accessibility program fills into a message box count as your draft. The hint makes way for them, you can
  send or undo them, and they are still there after a look at Settings or a restart.
- Building the Windows archive stops when its page and its desktop hold different versions of Shenora, and names both.
- When the desktop cannot open its window, it stops first and then says in a sentence what to do: which file is missing from
  the folder, where to get the WebView2 Runtime, or which environment variable points to one it cannot use. Before, a page
  without its script stayed blank, and a failed start counted as a success. `DOTNET_ENVIRONMENT=Development` on the computer no
  longer leaves the window blank. The start guide covers a window that does not open and the command-line program in the archive.

- Windows x64 previews can be unpacked and run without a development checkout. The archive brings the page, the
  desktop, the command-line host, .NET, start instructions and notices. The desktop offers to copy work
  from an earlier record into a separate folder and opens the copy on later starts.

- A connector reports that it stopped after its program has exited. That notice no longer clears the running status of a replacement.

- When some invitations fail as you start a group chat, you can see who could not join and why.
  The chat keeps the opening message ready to send to just those people in their original roles.
  Group sends and invitations already sent survive a long shutdown. You can stop an active speaker
  while another person is still joining.

- A message receipt now confirms queuing. Starting a helper tells the agent how to wait for its result.
  Agents take queued corrections and replies before handing back a final result. Earlier results stay with their files.
  Group sends now report which recipients could not take the message.

- Go on with an earlier home in this build (record version 47). Close Daoris and run `daoris-host import <earlier folder> <new folder>`,
  then set `DAORIS_HOME` to the new one. Conversations, settings, files, unfinished work and what was learned come along, and the
  earlier folder stays as it is. Unfinished work in a repository gets a branch and a checkout of its own there. If that cannot be
  made, nothing is imported and you are told why. Anything else that cannot come along is named.
- In Settings, choose which roles a colleague can give work to, where they work and whether to ask you first.
  It works in a new home, including projects without a repository. Results return to the conversation you started from.
- Have somebody else go on with unfinished work. Beside a talk with a companion, on their card and on the task's page you see what
  stands still, and give it to them with its progress, changes and files. You choose whether they work in their own role or in the role the
  task had, and see the model of each first. The result still returns to where it was asked for.
  A companion can say what is open in its project and take it on with your permission. The writer can also choose a colleague
  and pass the task on directly, leaving progress for that colleague without changing what the reader checks.
- Paste a Windows path when registering a repository in Settings. The folder and its branch
  watch work the same way as when you choose the folder in the window.
- Keep newly added companions in order even when their identifiers start with eight digits.
- Return answers across projects and check the latest request. Retry failed checks without
  paying for a second reading of the same work. Keep setup output and the reason a task stopped.
- See why a task failed and when Daoris scheduled a retry, even while you can step in.
- After you change a request, the last result stays in view and says that it is from before the change until the
  new version is back. You can still open, save or take it. A check that your change ended no longer reads as failed.
- The list and Home show the last words you can read: what you or an agent said, or a result that came back. Instructions
  to the agent and the output of its tools no longer appear there or above the message box. The conversation keeps them.
- Claude tool progress no longer appears as an unreadable reply during long tasks.
- Put what you typed where it belongs from the plus menu: change the task, or keep it for later work as project background or a
  role's practice. The form says whom it reaches and from when, and no longer asks you for a reason. Files go along with a change
  of the task. Where only words can be kept, the form names the files that stay in the box.
- A newly copied writer can act once on a reader's request for changes. Existing roles and explicit settings stay as given.
- Recover a conversation after temporary failures, keep permission cards answerable, and keep
  unsent words when composing Chinese text, closing a form or recovering a lost page.
- Start programs with the current tool paths and personal settings. Report the model and effort
  that actually ran, including after a change from the console.

- Type @ or use the plus menu in chat to find another conversation by title, project or participant.
  Choosing one starts an editable request.
- Send questions into another busy conversation. They survive a restart, identify the sender
  and keep different versions of a file distinct at the receiving end.
- A task's writer can pick up its own conversation after Daoris closes, with the same model,
  reasoning effort, files and open questions.
- Reopen a conversation where you stopped reading, find unfinished drafts and see who took over
  a task or returned a result.
- Keep the same Codex thread through a change of reasoning effort and a restart. Existing Codex
  conversations from the preceding build replay once when first reopened.
- Drop files onto the desktop conversation. When another conversation has the selected folder,
  open that conversation or keep drafting without its folder.
- A late reminder can still wake a conversation, resume it after a quota reset or close an idle program.
- Open the model catalogue with Ctrl+Shift+M and search for a model and effort together. Drafts survive the choice.
  A complete set of attachment cards replaces the duplicate material blocks in a message.
- Change the reasoning effort between turns on a live conversation when its driver supports it. The program keeps its
  context. The next answer records what ran.
- Connect a first account from the composer, give it a separate login or use the program's own. Claude Code and the
  example Claude ACP extension now give the window the link that returns to the waiting program.
- Change a model, effort or account below the draft without leaving the conversation. A choice can wait for the
  current work or be cancelled. Answers identify what ran.
- The desktop can start with one maker. Local accounts can use the program's own login and search path. An ACP
  extension example connects Claude Agent ACP, including model discovery and permission requests.
- Opening a conversation during a long host update leaves the window responsive.

- The model picker distinguishes the current usable context from the model limit. The context panel shows how the
  size was determined and distinguishes the startup settings from the maker's report of the turn.
- Claude, Codex, Grok and ACP drivers expose capabilities and effort choices for the selected login. When another
  agent takes over, the new message has its own label after the previous reply.
- Pick a recipient from search with Enter, then press it again to return to the draft. A role's duty stays visible
  even while its account needs attention.

- Start with one box. Find companions and roles by name, duty, maker or model, choose roles for each companion and
  preview a role in the chosen project. Tasks and permissions use the same cards. The project list leaves space for
  conversations and offers to open a project when empty.
- A handoff to a registered project now shows the roles of its workspace. Its suggestion is independent of which
  settings were last open.
- Settings has a way back that is always in sight and says where it leads: the conversation, Members, the inbox or Home. One press or
  Escape returns there however many pages were read, with the words, the reading place and what stood beside them as they were. Back
  and Forward now go page by page in Settings too, also with the side buttons of a mouse. A change that was not saved stays open and is
  marked beside Settings in the list.
- Choose among hundreds of models in one catalogue, in the chat and for a role. Search it, look through it by maker or
  use the keys. For makers with several accounts, search by which accounts listed the model. Nothing changes until you take a model.
- A conversation uses the context size its model has on the account at work: what was measured there, then what the
  maker lists for that account, then the usual size. Moving to another account or signing in as somebody else no longer
  carries the old size along, and an account where the model is too small for the conversation is passed over.
- See what a model can do before you choose it: context, what it reads, and its levels of effort by name, as your account reports
  them. A new direction in a chat now takes effort and account with the model, and a role offers the levels its model has. Nothing
  goes along to another maker. Where levels are not reported you can still write one.
- Drop many files into the composer at once. Two with the same name now keep both contents. A compact list in the
  draft and the conversation shows which files are there and which still need attention.
- Open a returned file from the question or from Outputs. Replies with the same filename keep their own originals.
  A restart between the answer and delivery no longer loses the session to ask next.
- Reading hundreds of files in turn reuses the indexes of earlier files. An edit on a drive with a different
  clock no longer counts as an old version just because its clock runs behind.
- A long conversation can give an earlier file reading less room while keeping its original available. When another
  maker takes over, it can look up just the lines it needs. An agent unable to open originals keeps the text.
- A batch of files gives the common directory once. An agent can distinguish versions, givers and extracted texts
  without reading a second list. Mentioning a longer file name no longer hides a shorter one.
- A branch points back to the words, calls and results as they stood when it opened. Starting a new direction no
  longer writes out all earlier files again. This changes the record format. Use a new home for this build.

- An agent can give files to a colleague or to another project's companion with its question. It names them as it was given them, an earlier version too, and
  whoever is asked finds exactly those in their own folder. Long lists and tables no longer have to be copied into the conversation. Files come back with the
  answer in the same way, also from a helper, and can be handed on by name. A companion at work on something else can give a file back and goes on with its
  own conversation. The next writer and the reader see which versions an answer was about.
- A conversation keeps its place on the computer when it goes on with another model. Others that wait for room no longer slip in between.
- Each project's checks and agents are planned by what they took in that project. A small project no longer waits because another one's check
  of the same name is large. What was measured before is learned again.
- When many agents ask for room at once, the computer is looked at once for all of them. Work in a WSL distribution is no longer
  planned by the small helper on Windows that passes it on, and Daoris no longer calls it idle when it cannot see.
- An agent given only the beginning of a long output, of an earlier entry or of a colleague's answer can go back to the original and read the lines it needs,
  or look for words there. It opens what its conversation has and what its brief gives it, and nothing an address in somebody's words points to. Long files in the
  window open and page faster: each version of a file is read whole once, not twice for every page.
- Paging and searching a long file kept in WSL or on a network drive takes half the time or less. A file saved from the window in parts is refused where
  somebody edited it between two of them and put its time back.
- The context panel identifies the source of each entry's token count. Opening a summary shows the records it covers.
- Changing models while waiting for a colleague preserves the wait. A reply or a new message starts the next turn.
- Follow-up questions carry earlier compactions forward. What was summed up for one question is not read and summed up again for the
  next, and a long exchange no longer ends with a colleague that cannot be opened. The questions and the last answer stay in their own words. A conversation
  you open from the last line of a long one starts the same way, and one from an earlier line starts with what stood there. Use a fresh home.
- Change the model of a conversation while colleagues, helpers or handed-out parts are still at work for it. Whoever goes on is told what is still out,
  whom it was asked of, which answers are already back and who waits for its own. Each answer reaches it and nothing is asked twice. An agent that is
  answering a colleague and hands the work over no longer sends its half-finished words as the answer.
- See what happens before a companion goes on with another model. One window says who stays, which model is at work, who is asked next and in what order, what
  goes along and every change so far. Open it from *Change model* under the box or from the conversation's menu. Until the next model has started, the
  conversation names whom it waits for, and a change that failed says which model could not take it. Handing a part to somebody else and choosing a model
  yourself are told apart from it there.
- An agent at work can look up who works in your other projects, in what role and what for, also when you gave somebody a project after it began. Each
  companion appears once, with their assignments and any exceptions for a room or repository. Settings show the permissions to consult and to assign
  work separately. Opening instructions describe the actions available to that role.
- An agent can ask the same colleague or companion more. The answer names the session it came from, and a question to that session goes on with all the
  two said before, after a restart and with another maker too. Asking by role or companion again still brings someone who starts fresh. A conversation
  opened from a line of a long one makes room for itself instead of failing where it does not fit.
- Follow what a companion asks others from the conversation where you spoke to them. Each question says whom it went to, what for, how it stands and what came back,
  and opens the line it was answered on. The one that was asked says who asked, and leads back. A question asked on, or asked in turn to find the answer, stands under
  the one it belongs to. Somebody further down the line who waits for you can be answered there and then. Helpers are told the same way.
- Give a companion a project from their own card in Settings. It shows each place they work, their role and purpose there and what they have under way, and
  changes any of it without going to that project's settings. A room or a repository can differ from its workspace or follow it again. Take them out of one
  place, or of all to keep them in the assistant alone. Work under way goes on.
  Name a new project in the same picker to start it with them. Picking companions before the place gives them their roles there too. A role picked
  by hand stays with that companion in the opening.
- Take somebody along from a project's conversation. *More* beside its title opens a conversation with that companion alone, in no project, and each leads
  back to the other. An agent that had only a role can be kept as a companion there: give a name and a few habits, add what was learned in that
  conversation, or have a draft written from it. The project's rules, permissions and words stay where they are. An older build refuses a companion's
  new `met` key.
- A normal reply to a request for a role or a companion's habits fills in the draft even after the conversation moves to earlier work.
- An agent behind an ACP program can call its next tool while an earlier one still waits for a person or a colleague. It can give the first one up and
  go on. Programs that speak an earlier version of MCP are answered in it.
- Offer tools over MCP, or use those of another program, from any .NET program with the Daoris.Driver.Protocol package. Rebuild and reinstall native
  extensions that use `McpServer` from Daoris.Driver, whose part for an agent's doors is now `DoorServer`.
- See the images and APIs of real compose and OpenAPI files among a project's dependencies. A list, an anchor or a merge key no longer makes the whole file
  unreadable. Another host or a plugin can ask whom a change reaches with the Daoris.Map.Analysis package, from any folder and with a reader of its own,
  or follow the registered repositories with Daoris.Map.Facts.
- Give companions their own pictures in Settings. Open a card by its name or picture, then frame, replace or remove the image.
- Choose a role without first opening Accounts. An account still to be checked no longer shows up as signed out.
- Keep Daoris's home on a network drive and work on repositories of this computer from it. On a network drive whose clock
  is behind, a landing waits for another tool that is still at work there. With its clock ahead, the first edit in a new
  working copy is no longer left out of the commit, or lost when the copy goes back.
- Read large sets of files together on a network drive. A folder already registered by its drive letter is
  no longer taken a second time by the share's name, or the other way round.
- Start a conversation with somebody. Your companions have a seat under the box, with their face, their role and what they are
  there for. One press talks to them, and a plus asks another one too. One list beside Send has the team, every companion and
  every role, and what each comes as stands next to it. Turn on *Have it checked* to make a companion's work a task that
  another agent reads. In the conversation every line, the heading and the list on the left show whose it is.
- See the right window while a conversation changes hands: it is the one of the agent that comes, and the last count stays after an agent's program has
  ended. Another host can explain a context the same way with the Daoris.Runtime.Context package: whose words are in it, what was counted, what fits.
- A plugin or another host can follow the shared work with the Daoris.Work.Facts package: who has each part, what is still out in which project and what came
  back. When you take back a file in a conversation, its record and the work given away from it now count the versions of that file alike.
- See what changed a companion's mind. A lesson can name the lines it came from, in the exact words and under the name of whoever said them, also another
  companion in the same chat. It goes with them to every role, project and model, and they can read back what was said around it. Keep one from any line of a
  conversation, choose whose it is, and correct or withdraw it there. What a companion learned for themselves is no longer shown to other agents.
- Keep a project inside WSL and its scripts run, its links lead and its checkouts are cleared. Setup, checks and local landing
  run in that distribution, which needs Git. On a Windows drive both systems now treat a link alike.
- Say whom you usually work with at a project, in what role and what for, under Settings › Roles or from the column beside the work. They come first
  when work starts there, is handed on or someone is asked in, and a press gives them a part. Agents there know them too, see a change when they look, and
  can ask one of them by name. A part that comes back says whom it was given to. Everyone else can still be chosen, and roles still decide what is allowed.
- Ask several companions the same thing in one chat, with or without a project. Each answers alone, under their own name and in their own role. Go on with
  one of them, some or all, and ask someone else in at any time. Whoever you call next hears what the others said since. A late answer shows the words it is to.
- Choose companions in Settings, at the start of work and when handing it on. Agents can also name a colleague when
  opening work or handing on a part. A companion stays the same in every role,
  project and model and takes along what they learned for themselves. What the role and the project learned stays with them,
  and a companion permits nothing.
- An ACP program now gets its configured environment during sign-in and account checks. Checking the account handles stray
  output and requests from the program the same way as starting a conversation.
- An agent with the record tool can find what you told another agent in a conversation with no task, in the same project, and
  see what you changed, took back or said another way since.
- When you change or take back a waiting message to a task's agent, the task, its files and whoever goes on with it or checks it
  follow, and the task's page shows it.
- Start and end programs from any .NET program on Windows with the Daoris.Hal.Windows.Processes package.
- Disposing a program started through Daoris.Hal on Windows now waits until everything it started is gone, so its files are free.
- Open a file while an agent is still writing it in a room for plain work, also on a computer without Git.
- Read commits, compare checkouts and change a repository from any service on the bus with the Daoris.Repositories package.
- Dependencies follow a repository whose `.git` was replaced, by a fresh clone for one. Registering or changing one repository no longer reads
  the other workspaces again, and a repository only Git can read, such as a partial clone, is read with a few programs instead of one per file.
- Registering a linked worktree says where its repository is kept.
- Find, sign in to and read provider accounts from any .NET program with the Daoris.Accounts package and the drivers it needs.
- Build a service, dashboard or session reader from packages and test it with an embedded kernel.
  Rebuild and reinstall native extensions that use the moved session, settings or display types or
  `RecordWrites`, which now lives in Daoris.Kernel.
- When a service schedules a message, it gets its receipt even if delivery is due later.
- Drivers can report a quota period with the allowance or model it applies to. The desktop uses these
  details for both the account and the reset timeline. It shows the original name for an unknown period.
- Read command output in the same viewer in chat, in the terminal and beside a file. It keeps the
  selection and the first visible line as more output arrives.

- Tell an unreported figure, a zero and a partly known total apart in usage charts, the calendar and rankings. Usage by day now
  runs to today, a limit at 99.6% no longer reads as full, and the overview and the model menu agree on how full the context is.
- Keep settings page names visible in narrow windows. Show overridden permission choices first in their group.
- Read the same Markdown in a reply and in a delivered document, including numbered lists and footnotes.
- Show a connector that exited normally at the end of a session as stopped.
- Install Claude, Codex and Grok drivers independently. Build a plugin format from packages with the Paper example.
- Install a native extension that uses another driver or format without registering its dependencies as extra extensions.
- Rebuild and reinstall native plugin formats against Daoris.Plugins.Protocol. Existing plugin.json folders are unchanged.

- Keep one document attachment and let each receiving agent open a text rendition beside the original.
- Build a driver from the SDK packages without the kernel. Rebuild and reinstall native extensions against this release.
- Let an ACP program reach the host's tools even when its own environment has no `dotnet` on PATH.

- Hand off a linked checkout between Windows and WSL across drives, including a home reached through a junction.
- Use the Windows platform as a package, install the offline doctrine tool and consume the React kit with NodeNext types.

- Find the kernel and platform contracts under Core. Git, WSL and command lines now have individual packages and test projects.
- Read common Git objects in process. Share new checkouts between Windows and WSL, including repositories in a distribution's own home.
- Stop processes with large working sets, skip the console helper for window programs and release cancelled environment requests promptly.

- Windows Git can follow a repository on a WSL or network share, make a working copy and
  deliver changes locally without editing the person's Git settings. A program started in the
  chosen folder gets the same permission for that folder.
- Pick the team or an agent beside Send and the project or folder below the message. See the
  participating conversations together, read a returned file beside the request and search the
  results by their contents. The context panel can show the entries behind an estimate.

- The conversation list brings questions, running work and unread replies within reach. Short replies
  share a line with the action to hand work on. Open the folder or branch below the box.
- A part can finish without shifting the rest of the conversation. Replies and files lead back to
  the right task even when two answers from the same room have identical words and file names.
- Windows can watch a WSL distribution's own folders through its Python 3 and Linux file events.
  Empty arguments now reach programs in WSL, including a model driver's choice of settings.

- Returning a task checkout keeps ignored files beside new work even in a new folder. A later build
  of another project no longer makes a hand-edited .NET output look safe to remove.

- The overview lines up members, tasks and their previews. Use the arrow keys to walk a group and
  expand or collapse a branch. The output list includes replies and files handed back from other projects,
  even when the conversation itself has written no files. Open one to read it in its own task.
- Code and changes share one reader. Pick several ranges to copy or send together. A selection that
  crosses folded lines includes them when available and marks gaps when the patch omits them.
- Hand work out from a direct conversation and follow each answer back to that conversation. Use a room
  in a project to keep related conversations and results together. Rooms of the same name in different
  projects have separate instructions, grants and histories.
- Conversations outside a repository no longer make Daoris read every registered repository again. A session that
  ends has only its own repository checked, commits made outside Daoris are still found as they land, and an
  unchanged repository is not written to the record again. A registered checkout that is missing no longer
  makes its whole workspace be read. Refreshing or correcting a dependency works again from the console.
- Writers that finish an answer between interruptions recover again. A short-lived checkout failure gives
  the same chance to retry to a writer and a reader. Saving a large tool result no longer waits behind Git.
- Open a saved result, a given file, a task's files or a file in a direct conversation's folder at once, even while Daoris
  prepares or clears a checkout. None of these needs Git any more. A long history no longer uses up the time sessions have to recover at start.
- Work that goes back to its first account after another one could not start waits for that account's reset. It no longer tries
  the failing account again. A session waiting at a limit keeps its account when Daoris is restarted.

- Conversations open grouped by project. Start with the assistant or use the plus by Projects to name a project or pick a folder.
  A team can give work to another project and bring the result back to the original request. The receiving project keeps the conversation.
- Follow a long answer by section, open the files it names in a table, and page through its results beside the conversation.
  Files with the same name in different folders need a path to open unambiguously.
- Capture now answers a provider's permission request when the decision is recorded. Previously a replay could wait for an answer that never came.
- The context panel shows the provider's breakdown when available. Deferred tools stand apart from
  occupied space. You can still inspect Daoris's estimates of the conversation's contents.
- Open the context bar beside the model to compact a conversation by hand. The transcript stays available.
- The bar and automatic compaction use the active model's reported window. A capacity can arrive before a count.
  The new compaction subscription requires a fresh format 43 store. Keep a format 42 store with its previous build.
- See the files changing while a reply is written. Read a command with its output and return to the precise step.
  An ordinary reply stays in recent conversations without asking for a decision.
- Tell files with the same name apart, see the lines changed and trace a result back to the turn that produced it.
- Open the bar beside the model to see its context window, the estimated size of each part and how much room
  remains. After a handover the next agent gets its own reading. Finished conversations keep theirs.
- Pick the instructions, skills, plugins, servers and settings a role brings. The conversation shows what its
  program found and what changed when another agent took over.
- A conversation and its task now share a side column. Open the working folder, people, context or results there.
  Move or hide groups, preview files beside their changes and return to the message each came from.
- Agents can ask a colleague or start a helper while they work. A successor and an independent reader receive the
  replies and tool results with their sources. Task history shows who helped and who took over in a conversation.
- The conversation leaves more room for the answer. A successful review folds to one line, a short reply shares
  a line with its controls, and the side columns start narrower. Chosen widths stay as they were.
- When the window is in the background, a Windows reminder can take you to a pending question, permission or decision.
  Choose a suggested answer in the inbox, type your own or leave the decision to the agent. Muted conversations stay quiet.

- An agent already on this computer that speaks ACP can join the team. A folder with a short `acp.json` says how it starts, and
  is added under Extensions. It then has accounts, models, permissions and Daoris's tools like the others. OpenCode is the example.

- Return to a conversation where you left it, with the step you were reading still open. New replies wait below.
  The message box stops suggesting that the agent is still working when the reply is complete.

- File, Edit, View and Help share the title bar with navigation. Ctrl+O chooses a working folder, Ctrl+Tab switches
  between recent conversations and tasks, and F1 lists the shortcuts.
- The sidebar distinguishes projects with the same name and remembers how the list was arranged. The conversation
  groups the work leading up to an answer. Deliveries appear under the answer and open in a reader beside it.

- The desktop sidebar opens the inbox, team and plugins directly. The conversation stays beside its files and results.
  Settings groups accounts by provider on request, shows usage and login state, and lets an agent draft an editable role.
  Role, permission and plugin settings share a scope picker. The inbox keeps unconfirmed actions available after a restart.

- New work for the team or one agent can start in a project, in any folder of this computer, or with neither. The list
  has the registered projects and the folders used lately, takes a typed path, and opens the system's own dialog. A
  conversation without a folder gets an empty one of its own. Switching never leaves the last project behind.
- The desktop now uses the independent components to start work, switch conversations, follow an agent and
  open results. A spreadsheet attached to a conversation opens in the output pane alongside its source message.
  The interactive preview runs the same window with a local host.

- An account can run in WSL. Sign-in, model discovery and work use the chosen installation. Changing where an agent
  runs keeps the conversation and leaves the old program's resume token behind.
- Give the team a file with a request. Each agent gets its own working copy of the original, including when a
  different agent takes over. A replacement writer also sees which actions have receipts and which need checking.
- The standalone `@daoris/ui` library has a local catalog, type declarations and 21 component families. The desktop
  examples let you switch conversations, find the source of a result and compare versions without signing in.
  The page gallery includes an assistant preview fed by Daoris view events. Its local host demonstrates permission
  requests, handovers and reconnecting after a restart. Start from the plus in the conversation list to
  ask the team or choose a role. A project is optional when asking the team.
- A person can keep an ordinary result even after a reader requested changes. Files named by the writer
  stay with the result when the room closes. A later writer gets the previous draft and the reader's comments.
- A draft, an edit to a queued message and a reason on a permission card survive a restart. A rejected
  message stays available for recovery while the person writes another one.
- Direct conversations and tasks use the same project and role guidance. History starts with the newest entries
  and distinguishes current decisions from ones the person revised or withdrew.
- A provider outage can pass work to another eligible agent or wait and retry. Sessions and their tasks show
  when a retry is pending. A full context no longer puts an entire Claude account on hold.
- The desktop reads plugin folders with skills and local MCP programs. The reading-list example in
  `examples/plugins` can be installed and used with Node. Slow panels keep their last display.
- An unavailable plugin service can reopen. Requests still waiting keep their original deadlines. A repeated
  press is recognized by its original content even after an interceptor has changed it.
- Starter teams can delegate at the place where they work. The person's account choices govern who can take
  over. A role no available driver can fill stays unassigned, including a reader with no read-only driver.
- Conversation search also finds the outputs of a reply. Permission cards show the gate's decision alongside
  the person's answer. Stopped parts no longer count as completed, and a stopped reader loses its live mark.
- A project delivery says what is not in it. Uncommitted changes, untracked files or commits on another branch go back to
  the agent before any check runs, and a branch with nothing committed is no longer offered as ready to land.
- Landing a checked change reads it again only if the change, the request or the project's checks differ. A main line that
  moved on, a program that had not finished or a new dependency scan no longer repeats a review.
- A changed request starts with a full set of attempts. When a copy for a check cannot be made, the task stops with the
  reason, and a check that runs out of time twice goes back to the agent with its output.
- No agent that wrote on a change can review it, also after several of them took turns.
- On Windows, files with Unix line endings no longer keep a finished copy from being saved, returned or shown.
- Search can find a match inside a collapsed activity, an attachment or an output and show it in context.
- In the output reader, a narrow pane gives the actions their own row. Log and table excerpts show whole rows,
  and the card below keeps its distance as delayed content appears.
- System extensions show which messages a running plugin service handles, what is waiting and what it has
  processed since startup, including for plugins without a panel.
- When a restart leaves an old snapshot in flight, the window keeps the last complete view without repeatedly reopening it.
- A plugin can now act as a layer of service, as HAL and the drivers do, with or without a display. Besides following and
  taking work, it can stand before another service's requests to let them on, change, delay, refuse or answer them. It
  can also open further readers of its own while it runs. A changed request still needs the sender's permission.
- Requests to a service whose plugin was removed are refused at once. They used to wait for a reader that never came.
- A conversation whose driver was removed stops and says which driver is missing, in the window's language. Resume continues
  the interrupted turn and the waiting messages once the driver is back. It used to fail for good if its provider had
  accounts, and otherwise to lose the interrupted turn. The same holds where changed settings no longer fit the driver.
- A role preview and a refused Resume say in the window's language what keeps an agent from running. Part of it used to be
  English.
- The record format is now 41. Use a new home and keep any older home for the version that wrote it.
- This repository's checks keep a green result for each project, page and tool test by the content it read. A later run,
  a rebase or a land repeats only what a change since then reaches. One run names every failure and keeps what passed.
  Setting up a worktree that is already in use keeps its packages and skips a restore that nothing changed.
  Removing a page file now rebuilds the desktop's page.
- The list, the page and what stands beside it now make one desktop. Each column keeps its width and gives way on a small
  window. Ctrl+K searches the whole history, settings and commands from any place. Alt+Left and Alt+Right go back and
  forward, and Ctrl+Tab steps through recent places.
- One editor writes every request, message and answer. Pick, paste or drop files, quote a passage, or open it wide for long
  text. Drafts and their files come back after a restart; a file too large to keep is asked for again by name. Words leave
  the editor only once they are accepted.

- The window reads as one surface. A conversation and a task share a heading, a writing box and a desk beside them for
  results, files, changes, context and materials. Work between answers folds into one line, and Markdown, code, tables and
  changes are drawn the same way wherever they are read.
- Grok Build can take over an ordinary session. Drivers share stream handling outside the session core.
  At a limit a reader keeps its read-only requirement, and a change of account preserves evidence of a fallback.

- Roles can use a driver without a sign-in or an account directory. The editor shows the driver's models and launch variables.
  File evidence keeps the spelling from the system that ran the action. Program starts use that system's environment rules.
- Starter roles use the configured choices and ready accounts. A reader can use a different provider from the writer.
  Changing provider in the editor clears the previous provider's account, model and effort.
- The host builds independently of the installed drivers. Start the console from `src/Daoris.Drivers`.
  Folder registration follows the operating system's case rules.
- A colleague can now refer a new question to a role already helping on the same request.
  The independent reader sees who supplied the supporting answers. A later wait names
  the task that finished. A reply on its way to the writer no longer asks you to step in
  when the colleague finishes first.
- A failed queue change during handover leaves the original agent's assignments intact.
  A replacement cannot claim to serve a message type the queue refused.
- Plain work and work on a repository now keep their space through a restart using the same lease.
  The window uses one timer for quiet sessions and account resets. Local checks pass an explicit
  `DOTNET_PROCESSOR_COUNT` through to MSBuild.

- Find sessions by task name and see the role and maker first in the sidebar.
  A writer can receive a quoted restart message without losing a retry.
  A team recognises an earlier answer even when the wording of its notice changes.

- Close Daoris while a writer waits for your reply on an ordinary task. Come
  back to the same question and answer it there. The team can finish the work
  and check it without asking you again. When a writer is waiting for a colleague,
  the session list shows that wait under Active.

- Find earlier work by the words in a request, a result or a file. In ordinary
  projects, writers and readers with access to history can consult the original
  work without asking for it again.

- Attach text files to a request, change a file by name and see the versions in use.
  A colleague can receive just the sources they need. Save the result as a text file.

- A role entrusted with a workspace's repositories can ask a colleague to start a new local
  repository for an assignment. The same team can find it again for the next request.
- Start a request in a registered repository with just the request and the destination. The team
  can begin even if the window closes before the reply. Open task still saves it for later.
- A lead can ask a colleague in another project to answer a question or update a repository.
  The board links the assignment back to its request from the start. A website change follows
  the website's delivery requirements before the lead reports it as published.

- An authorised writer can correct a previous writer's guidance. A lead can pause, resume,
  stop or redirect work it delegated when its role allows that action. The record distinguishes
  the agent's contribution from the person's own words.

- A project can carry guidance across tasks and models. A role can keep a working method
  without teaching it to the independent reader. Open a task to see the source and use of
  each version, correct it or withdraw it. The `learn` tool can be granted separately.

- A restart can pick up an agent's handover and put a project writer back in the same checkout.
  The existing checks still apply. New work takes known account limits into account.
  After ten minutes without progress or an identified wait, a session and its task show the
  silence. The session stays active and the notice clears when work moves again.

- An agent can hand unfinished work to a different model in the same conversation. Give the role a
  `hand_over` tool and a `cast.next` list. It passes on its progress and what remains. A model that
  already worked on the conversation cannot receive an automatic handover back, even on another account.
  You can also hand over a waiting conversation yourself. The conversation shows who requested
  the change and which models ran.
- Your answer follows a request when another writer takes it up. An agent gets a colleague's reply
  even if it stayed in its session. The team declines an unchanged assignment sent straight back or
  sent twice to the same place. A reader can verify the order of notes the writer says it recorded.

- Let a role correct its own result once when the reader asks for changes. Set `reviseOnce` to
  `true` on the role (off unless set, now on in the new writer template when no policy is given).
  When another agent reads a plain result and asks for
  changes, the same role gets the findings and the whole draft and corrects it, and a new reader
  checks the corrected result. A second request for changes, a reading that failed or a role
  without the setting comes back to you as before. Only your next change of the request gives the
  role another try; restarts and new attempts do not.
- Let agents organise a request among themselves. A role's setting can say what it does for others
  (`description`, kept apart from its private `instructions`) and whom it may hand parts to
  (`delegates`, each a role and the workspace it works in). The role that takes a plain request,
  `writer` unless you name another, sees those descriptions and hands parts out with `split`. Each
  part starts at once under its own role and workspace with only the words it was given. The lead
  receives each reply, who gave it and where, when all are back, failed or stopped. It can
  continue in the same session or pick up the replies in a new one.
  Stopping the request stops its parts too; pausing it holds the lead until you resume. The final result is read once by another agent with those
  replies in view. A change of direction stops the parts still out without counting as another
  of your decisions, and a late reply from one does not answer the changed request.
  On the board each part shows the workspace and role that answered it and links to its writer's
  session and to the request its reply goes back to. A part is never shown as being read on its own:
  only the request's whole result says another agent is reading it, and not while it is paused.
- Ask for work in your own words. **New task** accepts a request and the material it refers to.
  A writer returns a draft and a different agent checks it in a separate folder. Neither needs
  a repository. The result shows both sessions, the reported models and effort, and the findings.
  When starter roles use different providers, each gets a model and effort for its own provider.
- Change a request during a reading or after the result comes back. Earlier drafts and judgements
  stay in the same task's history. The next writer gets the changes and any findings. After a
  restart, work can resume with a replacement writer or reader. Stopping prevents further work.
  A repeated refusal to start the writer leaves a reason on the task.
- A reading counts only with evidence from the run that handed back the verdict. Project work
  follows the same principle. A change during checks withdraws the old submission. A fresh
  reading gets the updated request and its own session.

- A copy Daoris built can be removed by a plain `git worktree remove`, and the host publishes under the lean build. The
  build staged a package file from another volume under its whole source path, up to 175 characters from the tree root,
  so inside a copy paths passed 260 (nine copies needed long-path deletes); it now stages by the path relative to the
  NuGet package root, within 150 characters, and the staged file is listed once for publish, which failed with
  NETSDK1152 before.
- The count of step-ins is now a reading in Records, the `record` door's kind `stepIns`. It lists each change a
  person's seat (the console or the window, never a session or a service) made to a task, with its seat, verb, task,
  time and a cause read from what the board showed the task waiting on, and each page counts its entries by seat
  and by cause. The console reads it with the `record` press on a task or on `home`. Before, the count was kept by hand
  from the console's lines, and a claim carried no seat. Record version 33 adds the seat to a claim's staffing fact; a
  home an earlier build wrote is purged and an older build over a purged store is not supported (D2).
- Daoris now ships three starter roles, a lead, a builder and a reviewer, as templates. The first time a task needs a
  role and no settings at any scope declare one, they are copied into the person's `settings/machine.json` with a cast
  from the signed-in accounts, and `config.changed@1` says so (cause `starter`, naming the templates, the file and the
  session that needed the role), which the notes of that task show, as the settings row does; with no ready account, or
  no machine file, nothing is copied and the same fact says so once each time Daoris starts, naming the templates left out. A repository, workspace or room that declares its own roles takes no copy, and
  roles already on disk in the machine file are never replaced; once copied, the roles are the person's and a new build
  changes none. The templates are copied whenever a prepare finds no role declared at any scope, so a person who
  deletes every role gets them again; once any role is declared, none is copied. The record is version 34 (the new cause on `config.changed@1`); a home from an earlier build is purged,
  as always (D2). Before, no role shipped and a fresh home refused every first task for want of a cast.
- Builders are now told, after their last code commit, to run `node tools/size-census.ts` and set each ceiling their
  commits pushed OVER at the measured numbers, each ratio rounded up, in a commit of its own, and to name any unit
  that was OVER before their first commit and leave its ceiling. In S4's first run, eight of the
  other maker's fourteen failing readings had a ceiling must: a ratio rounded down, or ceilings set before a later
  commit.
- A line or message of a kind a driver does not know is recorded and changes nothing, and no longer ends a launch or
  rejects a turn. Before, Codex answered an unknown notice naming an unaccepted turn, a foreign thread or no turn, with
  a broken run, and Claude counted a line of an unknown `type` of another session as a broken launch. An unknown
  Codex server request is answered once with an error. A Codex approval request the schema names still ends a
  read-only launch. A Codex item of an unknown kind, which was recorded as malformed, is now an act of class "other".

- Delivery's preparation no longer replaces a generated path the task alone changed with the line's entry. Before, a
  task that regenerated `docs/decisions/README.md` (or `src/Daoris.Page/src/gen/**`, or `.claude/skills/**`) had it
  reverted on the person's land press, the recheck went red and the task could not land. A generated path takes the
  line's entry, absence included, only when the line changed it since the merge base; a path only the task changed
  or added keeps the task's entry, even where Git reports a conflict on it.
- Copies now returns a check or reading copy. Before, the save kept a checkout pending for the ignored files at risk,
  and every consumer copy held the declared set-up's build output, so its cleanup stayed pending; in S4's first run
  21 copies held 11.9 GB against the 10 GB budget and every new copy was refused, and a host restart freed nothing. A
  consumer's copy is now returned whole, except that a populated submodule (found at its tracked path in the index) or a
  `modules` folder in the copy's registration (`.git/worktrees/<id>/modules`) still keeps it pending. A task's copy still stays pending for an ignored file its writer made
  (regenerable output such as `node_modules` or `dist` is skipped; a writer's file in a set-up folder past
  Brought's 5000-file limit is not seen), but not for the ignored files the set-up made or the files Copies carried in. The record is version 32: a task's copy
  records what was brought on its hand-out. A home from an earlier build is purged, as always (D2).
- A repository is registered from Settings or the console's settings press: a repository scope that names its
  `repositoryFolder`, and optionally `mainLine` and `workspace`, is written and in force at once. The folder must hold
  a `daoris.json`, and one folder is not registered under two names; `outsideRules` stay read only. `open` needs only
  the repository, a title, a brief and a role: the folder and branch are the registration's folder and main line, a
  folder or branch given that differs is refused naming the registration, and an unregistered repository is refused
  with words that say to register it. The window's task form drops its branch field and its folder row.
- A writer's copy no longer fails when its branch name is already taken. A fresh home restarts its task and claim
  numbers, so a copy's `daoris/{task}-{claim}` could name a branch an earlier home kept, and every set-up of that
  task failed while Work retried. The copy now takes `daoris/{task}-{claim}.2`, `.3` and so on, the first name no
  branch holds, alone or with branches under it, and leaves the existing branches as they were.
- This repository's declared `checks` program is `node tools/rebuild-checks.ts --recheck`, so Delivery's proof runs the
  checks in its own copy. Before, it reused the receipt of the builder's own run of the same tree and passed in no time.
- A reading now avoids the author's maker first, then the earlier reader's, and marks itself a fall-back whenever it
  shares either. With one maker both the wide and the close reading are marked; before, only the close one was, and a
  wide reading on the builder's own maker read as no fall-back. With the author's maker and one other ready, both
  readings go to the other, and the close one is marked. Record version 31 stores the change. On a home holding real
  work, write the step-in count and the board out as text first (D2), then purge it before use.
- A later session on a task now starts with the task's notes, not the brief alone: the brief, its redirections and, in
  a fix, every note without an action whole (Delivery's findings and a person's plain notes alike), in the order
  written, then the other notes with words, oldest first, the newest within 8000 characters. A line
  counts the older notes left out, and a newest note over the bound is cut with a mark. The first start is still the
  brief alone.
- This repository's declared land command is `node tools/land.ts --push`, so a Delivery landing pushes main as the
  steward's own landing does. `tools/land.ts` accepts one `--push`, anywhere, in the plain and the expected form, and
  still refuses any other extra argument. Builders are told to build and test with `--disable-build-servers` and no
  longer to run `dotnet build-server shutdown`, which stopped every build server on the machine.
- A `redirect` on a task its last writer left ready (released or stopped), ready to land or with the person now sends
  it back to work, unless it is paused or its helpers are still settling: a fresh writer starts in its checkout with
  the words at the end of its brief, and `land` is not offered meanwhile. Before, the redirect only recorded the words,
  and a second press, `claim`, was needed. A redirect on a working task still goes to its writer and helpers; any
  other task, in checks, waiting, paused, settling or never held, keeps the words for its next start.
- A person's `land` press lands a ready task even when the destination's `daoris.json` sets `autoLand` to false:
  `autoLand` now means only "land without a press". The press checks the candidate again and, once its checks pass,
  runs the landing command. Before, it answered and returned the task to ready. The console now names a ready task's hold on its row, as
  the desktop does, and the press's answer says the task will show the outcome or the hold.
- A repository's setup, checks, landing command, plugins and terminal commands now start with the desktop's profile
  and program folders beside its `PATH`, so .NET tools such as `dotnet restore` run in them, and they find the person's
  stored logins as in direct use. Daoris's own Git still gets the `PATH` alone, and an agent's own session still starts
  from its account's `env` alone.
- Each press is recorded with the seat it came through, the desktop or the console, and so are the answers, notes,
  redirections, corrections and messages it writes. Words from the console read as "Console" instead of "You".
  Record version 30 stores the seats. On a home holding real work, write the step-in count and the board out as text
  first (D2), then purge it before use.
- `daoris apply` gives no rules (D39). The block it writes into a brief is where things are and what to read when,
  with no Rules heading, and `drop` in `daoris.json` is no longer read. A repository that wants a way of working writes
  it in its own brief, outside the block; this one keeps its own in `AGENTS.md`. Run `daoris apply` to take the rules
  out of a brief's block.
- Every role now has `hand_back` and Work's `status` from the start, so a writer on a fresh home
  can submit without doors written into the settings. Write `false` for either in a role's `doors`
  to refuse it. A writer's `hand_back` now submits its committed branch by itself, and `status`
  no longer takes `done`. A writer that ends without submitting, or hands back before its children
  settle, leaves a note on the task saying why. A home that copied the old `status` declaration
  into its settings should delete it, since it still offers `done`. An outside file can no longer
  declare `status` or `hand_back`.
- Run Daoris without a window with `daoris-host serve --seat console`. Follow live changes,
  answer permission requests and use the window's controls through [commands or JSON lines](docs/rebuild/51-surface.md#3-console).
  Quit before switching seats on the same home.
- Run a command from a session's Terminal, answer permission requests, send input, follow
  output and stop the program. Open Machine from the status bar for load, programs and
  storage. Costs and limits shows reported usage, amounts and reset times by account.
  Record version 29 stores reported costs and needs a fresh home or a purge before use.
- Task coverage now reports a failed dependency refresh even when an earlier scan still supplies
  evidence.
- Open a session's right-hand pane with Ctrl+Shift+E. Browse files and previews, compare
  changes with the copy's base, send selected lines and follow plans and artifacts by turn.
  The pane checks file contents and plan revisions and keeps browse pages out of the record.

- Hal now reports a withdrawn program start's rejected tree as missing throughout cleanup.
  A stop or kill during release could previously report that a group had ended.

- On Home, inspect checks and readings against their exact trees, follow findings through
  fixes and preview affected repositories as you write the brief. Request landing through Delivery,
  inspect merged checks and proof, page through task history and follow a retrospective's
  proposal as a task. Carried results identify their original tree and explain reuse.
  Delivery checks the task tip before reporting Ready. Record version 25 stores this evidence
  and restores the original task history page and boundary on restart.
  Purge an incompatible home before use.

- On Home, open a repository task, preview the checks on its destination branch and staff
  its role. Split work into ordered or independent children, follow waits and switch between
  a task and its session. Preview a pause, resume, stop or re-brief for one task or a subtree.
  If the tree changes, review the result before steering again. Record version 23 adds Work's
  task controls to the stored subscription. Purge an incompatible home before use.

- In Settings → Permissions, choose a scope and role, edit doors and answer times, and grant or
  revoke standing access. Explain a request to see the deciding rules and their sources. Permission
  history distinguishes an interrupted card from a gate verdict and shows who answered and when.
  A removed grant stays marked effective for any session still using it, with the reason.
  Settings refuses stale drafts across scopes. Edit outside references at their source. A scope can
  switch a registered plugin on or off. Record version 22 adds live switch evidence to version 21's approval history.
  Purge an incompatible home before opening it with this build.

- Add and sign in to Codex and Claude accounts in Settings. Cancel a login, check available
  models and see each account's reported limits in the status bar. Cast a role to a provider,
  account and model, order its fallbacks and see why a selected model is unavailable.
  If discovery stops after sign-in, the new identity stays visible. Refresh to finish the check.
  Record version 20 ties usage and limits to each home and identity. Purge an incompatible
  home before opening it with this build.

- Open Settings from the sidebar or Ctrl+K. Search effective values and their sources, edit
  General and scoped settings, or reset a key. A stale save keeps your draft beside the new disk
  copy. A refused reload explains why the last good settings still apply. Record version 19
  changes the configuration and window subscriptions. Purge an incompatible home before use.

- Find sessions, tasks and commands with Ctrl+K. Pin, rename and group sessions, mark them unread
  or mute their notifications. The desktop reopens at the last selected place.

- The kernel is a microkernel (D414): principals, messages and one gate that judges every principal alike, requests and timers, delivery from a record on SQLite, an act's start and its interruption at a restart. Who the owner is, roles, defaults and search live in the layers around it. The units still to move onto it (and with them the desktop) are outside the solution's build until each does.
- A process Daoris starts on Windows is made inside the job that ends it with its host, so a host that ends while it starts one no longer leaves it suspended in no job, running on with nothing to end it (seen as stray stub agents, their test hosts gone, after test runs).
- The kernel's platform code (processes and their job objects, program resolution, the machine's reading) is a system layer of its own, Hal (D413), which only the host references: every unit starts a process through the kernel's process port, its streams read as pipes and its input written without holding a thread (writes to an agent that stops reading still wait, one at a time, once its pipe is full, but hold no thread; a request to it can be cancelled, and a stop waits on it no longer than a few seconds before its process is ended), and the kernel, Access, Work, Sessions and Drivers no longer build where they start a process, declare a platform call or load a native library. Copies keeps its process records in `copies/held`; an older home's `copies/state/.network/held` and `copies/state/.scripts/held` are read by nothing and may be deleted.
- The checks select .NET, page and kit tests by changed inputs, following project references through every layer. `--plan` explains the selection without running checks. Desktop window tests run only with `--e2e` or `--all`. Kit tests remove their scratch folders even on failure.
- The checks print where the test step's time goes, a signal and never a limit: after the step, green or red, its wall time against the five-minute target, each test project's run (one whose test host ended before any result is named, with no results) and the ten slowest tests, read from that run's own trx files.
- Gemini CLI is a provider: paste a Gemini API key on its row in Settings, Accounts (masked, never shown back), pick the model to check it with, and the card says plainly whether Google refused the key, the key's tier cannot reach the model, it is rate limited, the model is unknown or Google does not serve this region (only a refused key signs the account out; an answer that says nothing of the key starts no agent), and takes the key again on the card; a role cast to it runs `gemini --acp` (pinned 0.72.1, no other version installs) with the key sealed in Daoris's own store (Windows data protection, under no agent's home) and handed only over the protocol, an untrusted folder and an ask-all policy, so every act it takes asks Daoris, a shell command by its command; a machine whose own Gemini policies or settings would drop or outrank that refuses the start and the sign-in, and a launch inherits no variable that moves where Gemini sends the key. What an agent says (its words, its errors and error stream, and what is logged of them) is searched for the keys Daoris holds, which are masked before any record, and an act it asks for that carries one is refused. It cannot call Daoris's own tools yet. A launch now also drops every agent maker's variables each driver declares (Gemini's `GEMINI_` ones and Google's keys, not Google's plain settings), so an owner's own Gemini key reaches no agent's shell.
- The OpenAI-compatible agent kind, which could not run (no program, no endpoint), and Codex's leftover ACP readings are gone; DeepSeek returns as a driver born from a recording.
- The map is configured by whoever the policy gives `configure` (root always), no longer by root alone; a correction keeps the actor id and is worded by the kernel (a correction an earlier build stored with the name "root" now reads as an unknown actor); the map's unused per-repository queries are gone.
- The units' clock is the BCL's `TimeProvider` (the kernel's `IClock` and `SystemClock` are gone); the tests share one fake that fires its timers as a test moves it, the accounts page's beat, the fleet's open, read and sign-in deadlines and the copy rows' poll run on it, and the rigs' waits end at one shared hang guard instead of budgets a loaded machine overran; the host rigs look again at each write or line of the host instead of polling.
- The tools keep one of each: the land uses the checks' lock mechanism with its own file (a killed land's lock no longer blocks every later land, and a land does not wait for a builder's checks), one rule says which files are a unit's production, one listing of tracked files serves the censuses, the reference census judges Views and Doctrine, and the worktree-remove test runs with the kit; `tools/fsx.mjs` and its tests are gone.
- Cleanup of Delivery: the separation guard no real reader could reach, the unread `Waiting.NextAct`, the unreachable pattern on the bus and the dead test line in `tools/units.json` are gone.
- The page has a gallery for development (`docs/rebuild/14-window-design.md`): every atom and molecule drawn in its variants and states, light and dark, English and Chinese and narrow, at `/gallery.html` on the dev server, never in the build; `npm run capture` takes one picture of each in each frame with Microsoft Edge. The style check now fails a literal font weight, a `var()` fallback and an undefined property, and what it found is fixed: the right panel's chevron keeps still under reduced motion (it named a duration that did not exist), and a menu's list stands on the overlay ground as dialogs and toasts do.
- A Codex account can be signed in from its card again: the sign-in runs through Codex's own app-server login, showing the browser sign-in page to open, or a device code where the browser login cannot start; where the server offers no device code either, the card says so and offers the browser login again. Signing in always logs in (an account on the machine's own sign-in is read first), and Codex accounts sign in one at a time.
- Codex agents run commands on Windows in every mode: each session states Codex's Windows sandbox, its whole sandbox policy and that the copy is safe for git, and Daoris writes nothing into the account's home. Each session also states the copy untrusted, so Codex no longer marks it trusted in the account's home and loads its own `.codex/config.toml`; a folder the home already trusts still loads that config. The mode an agent shows is the one its thread opened with; a thread that opens wider than asked is not run. When a Codex session that may edit its copy on Windows shows nothing for 30 seconds in its first turn, its story says "Codex is preparing its Windows sandbox for this account. The first run can take a few minutes." (in Chinese: "Codex 正在为此账户准备 Windows 沙盒。首次运行可能需要几分钟。"); the session is not stopped.
- Account usage supports arbitrary window lengths, grouped quotas, currency or credit balances, and prepaid balances. Reads name their source and give a translated failure reason. Window shares still determine headroom.
- Repository pages opened from Settings, Repositories have a *Dependencies* section with uses, users, unmatched and ambiguous consumes, coverage, and evidence that opens in place. The owner can refresh the map or add, suppress, pin and restore an edge with a reason. Committed `map.kinds` extend the workspace's surface kinds.
- The checks run one at a time. A second run waits up to `DAORIS_CHECKS_WAIT_MS` and can take over a dead holder's lock. Checks and fast-forward lands reuse a green receipt only for the same tree, tool version and selection base (the merge base or `all`). An empty diff leaves no receipt. Use `--recheck` to force a run.
- Settings, Accounts shows fresh quota: opening it reads every stale account (and again every few minutes while it stays open), each reading says how long ago it was read, a window past its reset reads free, *Read all* sits beside *Read usage*, the accounts stand with the most room first and the one a limit would move to is tagged *Next*.
- The repository map (`Daoris.Map`, D407, `docs/rebuild/33-map.md`): which registered repository depends on which, with evidence (file, line, commit, blob), read from manifests, .NET projects, compose files, OpenAPI specs and each repository's own `provides`/`consumes`; a rung per edge, consumes nothing provides kept and shown, candidates shown where several repositories provide one key, coverage per repository (readers, files none understands, files skipped, what could not be read), stale halves marked when a line moved, and the corrections of whoever holds `configure` kept as facts, each with its actor. The assistant reads it with `read_dependencies`; `daoris map refresh [repository]` reads again. It refreshes at start, at registration and at a session's end, never on every fact of a line.
- A tracked index of Orca (`docs/entries/orca-index.md`), by job: its files, what they do and where each stands for Daoris, so every fix, brief and review starts from how another desktop for coding agents does it.
- The Daoris assistant's code is named for her (`Assistant`, `AssistantTools`, the `agents.assistant.*` words, her `assistant` folder in the home), no longer `Desk`; nothing she does changes.
- Her first start spends no turn: a standing line stands with no part, her first word (root's, or a told note) opens it with her brief before that word, and a fresh home shows *Get started* and no wait for an account. Her queued notes stand in the catalogue's words (root may remove one, never edit it); the word a session's end tells her is kept once, and a failed telling is tried again after a pause; her links wear how their sessions ended; the story window counts root's words it leaves out; her asks name her as the Daoris assistant.

- The assistant's conversation runs on Lines: she is a standing line, so her turns, her queue of root's words (withdraw, reword, send now), *Stop turn*, limits and moves to another account, the machine's place and her resume after a restart are the line's, and her own turn engine, `story.json` and `session.json` are gone (`docs/rebuild/17-assistant.md`). A session's end is one word told to her line, once. Her conversation from before this build is not shown and her earlier agent conversation is not resumed; her id is kept, so the sessions she opened are still hers. A long conversation costs no more per change: a line folds each new fact onto its kept state and builds rows from its newest messages. The place root is looking at is no longer told to her.

- Lines can hold a standing line (`docs/rebuild/05-lines.md`): a conversation with no copy, repository, Work session or landing, whose owner gives its role, folder, tools and brief. It has a builder line's own pieces (queued, withdrawn and sent-now words, *Stop turn* that waits for root's next word, moves at a limit, parking, resume after a restart, the scheduler's place and its reason) and keeps every message with the tier that ran, not only each turn's last. The assistant does not run on it yet.
- The assistant's line offers *Stop turn* while her turn runs (the press and the words of a builder's session): an unattended hand-back turn can be stopped from her page, and nothing starts on its own until you next write (what waited is answered then). A session ended is said in one sentence in her prompt and in `read_sessions` (which now says *stopped by root* for a session root stopped), and a landing Delivery refused still reads refused after Daoris starts again.
- Four panel and digest defects closed (`docs/rebuild/19-rail.md`): her *Since you left* digest counts what came in words, not a raw key; Checks says *Checked once a commit is submitted* until a session has a landing; Sessions lists a session she opened whose line is not there as itself, worn with how it ended (or *Not reported* where neither is known); Usage with no account is empty, not *Not reported*.
- The right panel is panes picked by tabs, one at a time (`docs/rebuild/19-rail.md`, `13-window.md`): a main session has Sessions (what it handed out, with role, cast, stages and Stop, and how many landed and failed today) and Decisions; a session has Changes, Checks, Agents (each start opened on its context, servers and tokens; the account windows) and Decisions; Home has Machine and Usage; Settings has none. Every row has one anatomy, five rows then *Show more*, and opens in place. Each tab has its figure and a dot, which the strip's toggle shows while the panel is shut; the edge drags (no narrower than 220, the pane keeps 320), and the width and the tab of each kind of place are kept. The eight stacked cards, the detail over them with its Back press and the figures of nothing ("0 at work", "0 open") are gone.
- Codex is driven natively over its CLI's `app-server` (D406, `docs/rebuild/02-agents.md`), as Orca does, and the ACP door is kept for other agents: the run's tools are the thread's `dynamicTools` (no endpoint), each approval reaches the same gate as before, a limit, a sign-out and an overload are read from typed frames (`codexErrorInfo`, the rate-limit snapshot) with the reset the snapshot gave, and the windows, the context and a turn's tokens come from typed frames. Codex's regex rows for a limit and its quiet-ends watch are gone; its sign-in still uses codex-acp until the next slice.

- A session the assistant opened that ends hands back (D405, `docs/rebuild/17-assistant.md`): one note enters her story (*From builder · atlas: landed on main at 7a3a364*, or failed, stopped by you, refused at landing, given up), with the builder's closing words folded under it, and starts her next turn, so she reviews, sends it on or reports without waiting for your next word. A turn that runs waits, and endings meanwhile start one turn naming them all; with no account ready the note stands until one is. The turn's tier shows on the notes that started it. Her story is kept in her folder, so a restart shows her conversation again.
- The Daoris assistant's conversation is a session (`docs/rebuild/17-assistant.md`, `19-rail.md`): the conversation you open is the assistant, as in Claude Desktop, and she hands out work. Her session stands first in the side list with the sessions she opened nested under it as linked rows (state, role and repository), her page has the bar naming who is cast, her stream, her asks in the dock and her composer, and when she opens sessions her stream holds one *Handed out* card listing them, each a live line that opens the session (the same rows as the side's). Home's composer has the door pick, *Assistant* first and then the repositories; either way the window opens the session the press made, the words standing first. The rail's Assistant tab, its region, its page code, the Ctrl+Alt+I key and the words only they used are gone: the rail is the cards of a session, and Home, Settings and her own session have none.

- Three window defects closed (`docs/rebuild/13-window.md`): the words sent from Home are brought into view as the session they opened (the window opens it; before, the thread row they named was drawn nowhere); the palette never lists a link such as *A role decides these...* as a press, and lists a waiting session's acts once, on its line.

- One toast, a status bar that says each fact once, and a palette that never offers an install (`docs/rebuild/13-window.md`): the window has one toast at the top right under the strip, which names the soonest wait, says how many more new waits stand and can be dismissed (a short outcome takes its place for four seconds), instead of a stack that covered the Say and Stop buttons; the status bar says *Working: n*, *Waiting for the machine: n* (only while something waits) and *Accounts: a of b ready* on the left and the open session's role, repository, account and the tier that ran on the right; and an act that installs, updates, removes or signs out is no palette row, with places and openings before acts.

- Settings is six sections and the Studio is no place (`docs/rebuild/13-window.md`): General holds the theme, the language and the answer times; Accounts; Roles; Permissions ends with History, the audit; Repositories and Plugins are sections of their own. The side is *Back to sessions* and the six, with no count; Ctrl+2 opens Settings; a wide pane draws settings in two columns.

- The window has no activity bar (`docs/rebuild/13-window.md`): the side panel's head holds *New session*, *Home* (with the one count), then the session search; its foot is the *you* row, which opens Settings. At 720px the title strip's search is its glyph alone and the count keeps its own slot, so it never stands over Ctrl+K.
- Three permission gaps closed (`docs/rebuild/02-agents.md`, `21-gate.md`, `06-work.md`): Codex's Ask is its `read-only` mode, so an edit or a command reaches the gate instead of running unasked in the copy; a landing that changes `.claude/` or `.codex/` at any depth or `.mcp.json` is put to root as one that changes `daoris.json` is; and a `bash -lc` or `zsh -c` script is judged part by part like `bash -c`.

- A Codex account's card shows who it is signed in as: its usage read also asks the app-server `account/read` and takes the address (never `auth.json`), shown on the owner's card alone and kept in memory only; a signed-out or failed answer leaves the card without one (`docs/rebuild/02-agents.md`). The stub answers `account/read` as an `app-server` mode.
- What needs you is said once (`docs/rebuild/13-window.md`): Home lists each wait as one line, soonest deadline first (a permission ask about to be denied is first), with its card inside the first; the title strip, Home and the side list count the same waits, a signed-out account included; a title stands on one line cut with an ellipsis and *Needs you* is said by the heading alone; and the causes say what happened and what you can do (*Stalled: two turns with no commit. Tell it what to do, or stop it.*). Home's Running, Finished and Earlier bands, its filter box and the thread's progress and edge lines are gone; the side list keeps them.

- The permission card says who wants what and where in one headline (*The builder in lantern wants to run a command*; `docs/rebuild/13-window.md`), drops its sentence about the buttons for a tip on *Once* and *No*, and, where nothing but you is waited on, shows a chip that counts down to when the ask is denied unanswered, red in the last two minutes; one answer goes out per card, however many keys or clicks. *From now on* is one list of six items (this session, 1 hour, 1 day, always in the repository, always everywhere, and *A role decides these…*, which opens Settings' rules) and *Never* two (the repository, everywhere); the pattern field is labelled *Matches* and stands at the head of each menu. The card no longer offers a rule for a workspace or one reviewed by a role: type those in Settings. With the focus in the card, Enter gives *Once* and Esc gives *No*; never a standing answer by a key.

- A file held by another process when Daoris starts (the accounts file, say) no longer keeps the window from opening: the window comes up, says the part failed and is retried, `host.log` says why, and the part stands once the hold is let go.

- A part of the window that fails to load is said, not left blank (`docs/rebuild/13-window.md`): a toast says it failed and is retried, the retry waits longer each time, and the toast goes once that part stands again. Each *Get started* step still to do has an *Open* button to its place, but the step that waits on root, which stands in *Needs you* with its title as the link.

- The records (route slice 11B2, `docs/rebuild/13-window.md`): Settings, Permissions opens with *Rules you made* (an entry a rule, newest first, a Never's among them; its uses, last use and end), then the acts, then Daoris's rules from the start in a closed fold; an answer that made a rule holds *See the rule* on its audit line and on its session's *Acts* line, each only while the rule stands. History, in Permissions (`settings/risk`, and `settings/risk/<session>` for one session), lists each decision (an ask answered, a refusal, a rule made or removed) with its rule and session, and the session's rail links to it. Home shows the machine (how much runs and waits, what is free, each thing that waits with why and when it starts anyway, and the checks and copies that run; a running session is in the side list, so only counted) beside the list of waits or as a fold, and the status bar says it. An audit line says its outcome and draws no state word. A list in a Chinese sentence is joined with 、, a label and value with ：, and a started session's line no longer repeats its agent. The answer times are a fold of General (`settings`).
- Words sent at a repository are brought into view as the session they opened (route slice 11B1, `docs/rebuild/13-window.md`, `06-work.md`): the side list holds each session as its own line, in the band of its state, and a wait stands in Home's Needs you as one line with its decision card inside. The Asks place and its activity are gone (Settings is Ctrl+2).
- A permission card has four answers, *Once*, *From now on*, *No* and *Never* (`docs/rebuild/06-work.md`): *Never* answers no and writes a deny rule for every role at the scope you pick; the time grants move into *From now on*; a card that changes configuration or the rules offers *Once* and *No* alone.
- The window's words (route slice 11A, `docs/rebuild/13-window.md`, `14-window-design.md`): a session is a session (never "line" or 这条线), root is *you* / 你, an agent's start is a start (never a "part"), a role is filled by whoever takes it (never "holder", "cast" or four Chinese words), *Needs you* and *Running* name the sections and the state marks, and no Chinese sentence holds an English word but a product, file, command or key name; agents are named once, from `agents.provider.<id>` ("Claude Code", "Codex"), and an account's tag is "Claude Code 1" (the command form `claude-code #1` still finds it). A session you stopped is drawn *Stopped*, not Failed; a retry for want of an account, a stalled step and a reader requirement say it in words and not by an exception, a unit or an id; an exit card with no role tried ends with no heading over nothing; the palette's same-named acts say which row they are on; "No account is ready" names every cause; the stub's `stub:ask` takes a raw input that is not JSON, which had ended its part as fatal. One catalogue test reads every key in both languages.
- Cleaner accounts (`docs/rebuild/02-agents.md`, `13-window.md`): one account record with no number no longer hides every account (and the next save no longer loses them); a sign-in stopped at the time limit says the limit the fleet really used; a remove that fails says part of the sign-in may be gone and to sign in again; the account list's and the provider list's filter boxes stand where the window's own rows say so; a row the window brings into view is no longer pulled back once you scroll, touch or press a key.
- A copy being made has a row and blocks nothing (`docs/rebuild/03-copies.md`): *Making a copy* stands while a clone runs, and the clone no longer holds up other calls on the repository.
- A parked line takes its copy back outside its gate (`docs/rebuild/31-parking.md`): the retake can wait in the copies' queue without holding the line's other work.
- A helper is the session (`docs/rebuild/32-helpers.md`): what a sub-agent says or does in Claude's session is no longer taken for the session's own words, its last message or a break in it; its tool calls and permission asks carry the call that started it, for tracing, and are judged as the session's. Codex's helpers never reach the session as its words (nothing changed).
- Settings, Accounts lines align (`docs/rebuild/13-window.md`): each usage window kind has its own slot on the line (the weekly one stands in the same place whether or not the account has a five-hour window), a long name keeps one line with an ellipsis and its full text on hover and in the opened card, the accounts filter stands at the list's right edge on the heading's line, and an opened card's plan and two meters stand in order.
- Settings, Accounts uses the desktop's width (`docs/rebuild/13-window.md`): each account is one line (state, name, provider and plan, two usage meters, where it stands) that opens in place, open when it needs you, signs in or failed; the providers stand in a column at the list's right from a 71rem pane and after it below; a filter box and the palette find an account by its label, provider or plan; and whatever an act just made (a signed-in or added account, an added repository) is opened, scrolled to, marked and focused. 账号 is the Chinese word everywhere.
- Account problems after signing several in (`docs/rebuild/02-agents.md`, `13-window.md`): cards stand newest first (signed in, then not, then switched off); every card has *Remove* with a confirm (its own sign-in folder goes, the machine's own never does, and a number is never reused); a stopped or abandoned sign-in offers *Sign in again*, and switching off during one ends it; the provider list installs first (*Install*, then *Sign in*, with the adapter's version and *Update*, progress and *Cancel*) and a sign-in no longer installs; each way Codex's device-code sign-in could stop without a word now says why on the card.
- Accounts the owner's way (`docs/rebuild/02-agents.md`, `13-window.md`): an account is added with no name (pick a provider, then sign in), is shown by who it is signed in as or by the owner's *Rename* (else "<provider> account"), and is named outside the window only by its kind and number (`claude-code #1`); a provider list (with a filter box once long) replaces the agent chips; an adapter's install is said before it runs and *Cancel install* stops it cleanly; accounts moved to Settings, Accounts. The card's name is the display name, else the address; a label is at most 60 characters and cleaned; a cancel after the install's handshake says it had already completed.
- First use has no dead end (`docs/rebuild/02-agents.md`, `13-window.md`): a sign-in runs the agent's own login (Claude's terminal login, Codex's device code) and the account card's browser step shows its address and code with an act that opens it; words at a repository with no ready account are refused up front with a link to Settings, Accounts; Hand over is a menu of the agents ready; the repository pick has a label, normal width and stays after a send; an account's default name is a placeholder; the title strip's count opens the oldest thing that waits; a place opens at its top; a setting with no form is a read-only line; the roles are cast only among kinds the window can add; no variable named for the agents or their makers reaches a launched agent. A signed-in account's card says who it is signed in as (the name, the address and the organisation Claude's own profile in the account's home keeps; none for Codex, which keeps them only in its credential, never read), on the card alone.
- The window can be set up from its own screens (`docs/rebuild/13-window.md`): the left and right panel toggles stand on their own sides and cut at the same widths as the stylesheet (64rem was closed in CSS and open in script, so the toggle did nothing at 1024px), hiding the left panel no longer brings the right one in, the right toggle's glyph is drawn again (its class collided with the rail's), the account form is numbered steps with a visible, prefilled name box, a refused form names what is missing in both languages, a signed-out account says not installed or installing, and Home stands the Get started steps.
- A session whose builder has nothing to do holds no process and no place (the kernel route's slice 9, D404, `docs/rebuild/31-parking.md`): when a turn ends with nothing to tell, its agent process ends and the machine's place goes back at once, and the next word resumes the same conversation on the same account (a limited account waits for its reset; a conversation the agent refuses goes on as a briefed part). The session's row says it is parked and what it waits for, in both languages, and no restart turn is told to an idle session when the host starts (one whose turn had ended and was not yet decided resumes, so its turn is decided). Finish is a word like any other and wakes a parked session; a turn the agent never said had ended (Codex's quiet end) is not parked, since its prompt may still run; after a restart a parked session takes its copy back before a hand-over or a finish uses it; and the scheduler no longer judges a session without its own builder's place. The exit watch of a resting run is gone, since none rests. Whether a resumed conversation still hits the maker's prompt cache is measured at the owner's next real run.
- One in-memory scheduler decides what runs at once, from the machine's measured headroom (the kernel route's slice 8, landing (a), D403, `docs/rebuild/30-scheduler.md`): every command check and every new copy slot is admitted against what that work took the last time it ran (a processor, memory and disk reading on Windows, no dependency), Daoris first with nothing reserved, fairness by repository, then session, then age, and a check granted on a busy machine runs under a stretched span (at most three times its minutes). The lease files, the copies cap (`max`), the disk floor, `heavy` places, the 250 ms poll, the network git's four places and the keeper's 30 second recheck are gone; `heavy` in a declaration is no longer read, `run_check`'s timeout covers the run alone and its answer says how long it waited, and a waiting check says why on its requirement row, and a waiting copy on its copy row, in both languages (the scheduler has no rows of its own). An old home keeps the files `delivery/leases` and `copies/state/.network/leases`, which nothing reads: land with nothing in flight and delete them.

- Agent sessions are admitted by the same scheduler (the kernel route's slice 8, landing (b), D403, `docs/rebuild/30-scheduler.md`): a builder's part, a reader and a role holder start only where the machine has room for what that session took the last time (an estimate of 1 GB and one processor until it has run once; after that its own memory, its processors staying at the estimate). A line never waits for it: its next part holds a ticket, opens as soon as the ticket is granted, and meanwhile its row says why and until when, in both languages, while a stop, a hand-over, a finish or a word is answered at once. A reader waits for the machine only as long as its own span and still has its whole span after it; a role holder waits only as long as its turn leaves; each says so on its own row, and either is refused at once where its agent has no account open. An account's limit is handled as before: the line moves to a ready account or waits for the reset. The assistant's turn is never queued. A check teaches its cost only where it passed, and a session its memory at its own end (a cancel or a finish), never at a failure; a run that ends cancelled clears its account's failure count as a finished one does; and a part briefed again after its resume was refused starts on the account the owner picked, else a ready one, else its own (on a busy machine it waits, and is placed as any waiting part once the machine admits it). A part that waits for the machine and is placed elsewhere, set to wait for an account's reset, or handed over gives its place in the queue back.

- A permission lasts once, for this session, for a time (1 hour, 1 day) or always (the kernel route's slice 8, D402, `docs/rebuild/29-lifetimes.md`): a rule gains `until` and `session`, read at the act by one filter and swept at the next write with a `rule.expired` fact, a session's exit ends its grants, the bound holds a grant's end like the grant, and a card offers only what takes effect (where a stricter rule still decides it offers once and no, naming the rule). A `policy.json` written before keeps every rule as an always. Before reverting this build, remove the lifetime rows in Settings: an older build reads a timed or session allow as an always.
- The last identity checks in Lines are permissions or plain fields: a hand-over leaves an account root picked only for a caller holding `operate` (refused "no permission for operate" otherwise; Lines' own hand-overs hold no act and never leave it), a queued word is withdrawn or reworded by whoever said it, a brief tags every speaker alike ("root says: ..."; only Daoris's own `lines` and `delivery` notes stay untagged), and the story words every speaker through one function. No stored shape changed.

- Root has one name and nothing judges it (D394, D396, D397, D401): `ActorKind.Root`, `IActors.Root` and the resolver `root` (one constant, `IReviews.Root`) replace the owner as a permission class, in code, catalogues and `policy.json`; an old home's `policy.json` naming `owner` is unreadable and its rules go to root, and a stored record naming `owner` as a resolver is no longer read as root's. `IPermits.IsRoot` is gone: the gate allows the seat's actor as an attribute of the principal, and one bound (unrestricted for the act at the place and below) lets any writer hand a pattern act on. The assistant's cards no longer carry who said the words, and her kept `session.json` id is no longer checked against the ledger.

- The Daoris assistant acts through the same decisions as every role (the kernel route's slice 7, landing (b), D401, `docs/rebuild/28-words.md`): her `open_session` is `ask.part` by the one open path, her six configuring tools are `configure` (the owner's card the first time: once, always for the repository, its group or the machine, or no), `read_sessions`, `set_rule` and `remove_rule` are new, and her session is stable (`session.json` in the desk's state folder keeps its id and her agent's conversation across a restart). The gate decides a held act honestly (allow where held, deny where denied, else the owner's ask), one bound replaces `Grants` (a holder of `grant` tightens any role; a held act is loosened only where the writer holds it; loosening a pattern act, `run`, `land` or `ask.part`, is root's alone), a harness ask of a role outside a session is decided at the repository of its paths, and the starting `ask.part` rule names `builder`. The set-up's `set` and `apply` presses of an actor that is not root are decided (`configure`, and a landing of `daoris.json` and `daoris.lock` for what writes them), an apply applies only the plan its card showed, a non-root mode change away from `ask` is refused, her `set_rule` and `remove_rule` ask for `grant` first, and a regex that overruns its time no longer lets an ask of a role answer for the owner. **A home whose `policy.json` was already written keeps the `*` rule**, so there her parts still go to the supervisor until the owner changes that row.

- The owner's words reach work by one door with no model in it (the kernel route's slice 7, landing (a), D400, `docs/rebuild/28-words.md`): said at a repository (the console's `open <repository> <words>`, replacing `ask`), they open a builder's session there at once, titled by the first line and briefed with the words; with no repository picked the Home composer puts them to the assistant. `Work.PartAsync` is the one open path, for the owner's say and a builder's `ask_part` alike; the `intake` role, its agent turn and its file are deleted, a title may repeat, and a thread with no session is idle, not waiting.

- The old words `quest`, `run` (for a landing) and `lane` are gone from code, row kinds and ids and both catalogues (a pending question's asker `line:<id>` is the one stored name that changed, and nothing reads the old) (the kernel route's slice 6 clean-up, D399, `docs/rebuild/27-session.md`): rows of kind `session` (Work, and the asks page's) and `landing` (Delivery), `session:<id>` as a builder's asker, and the window says Session / 会话 (a session asked of another repository, 子会话), Landing / 落地 (并入 only for the git merge) and Part / 段 (an agent conversation). A send-back of a candidate is worded as that, not as a stop of the session. `Lines.Restore` reads the ledger once. A session's log no longer copies its title, brief and words: the ledger holds them and the line is handed them once.

- An old home's question log is read as the rebuild reads it: a question an earlier build withdrew (fact `taken`) is no longer read as withdrawn, so it comes back as an open card the owner may answer or withdraw; no reader of the old word is kept (compatible builds). A session's exit and opening now record who did them (`by` in the ledger), a stop recording whoever pressed it; a line whose session exited opens nothing when a saved timer or an account change wakes it; a landing cut short between the quest's exit and the line's close is closed and tidied at the restart; a say raised after the landing is seen is refused.

- Rhythm cleanup, behaviour items: a session whose first part cannot open (no account is ready) is no longer given up by `StartPart`, so its line's own timer is the one retry and an exited session is never opened again; `Lines.Restore` asks the ledger and resumes no line of an exited session; a say the builder left open is withdrawn as the landing is seen, before the slower calls under the line's lock; separation compares sessions (the asking session is the work's), so `Lines.MakersOf`, `DeliveryOptions.Makers` and the makers lists are gone; the window's stop and the console's stop are one path, worded by who pressed, and "is this root" is asked of the Gate alone; the ledger's `opened` and `exited` carry `by`; the question log says `withdrawn`, not `taken`; `LandAsync` reads and appends under one lock, so a session has one `land`.

- Work's ledger is three facts, `said`, `opened` and `exited`, in one `ledger.jsonl` (the kernel route's slice 6, landing (b), D399, `docs/rebuild/27-session.md`): `AskAsync(words, requirements)`/`PublishAsync` became `SayAsync(words, by)`/`OpenAsync`, `CloseAsync(Closing)` became `ExitAsync(session, landed, reason)` (landed `line@tip`, a reason, or neither; the same exit again is one, a different one is refused, a landed reference exits one session only), and `Phase`, the take (`TakeAsync`, `Lines.Taker`, `Work.Held`), `Closing`, `BoundWitness` and `Requirement` are gone. A session is open from `opened` until `exited`, so a host's start now starts every opened, not exited session that has no line: one published and never taken is no longer left waiting for good. The Asks page loses *Requirements* and *Waiting for someone to take it*; quest and lane read session (任务 became 会话) and the composer says Say (说). **An old home loses its ledger:** `asks.jsonl` and `quests.jsonl` are not read, so its `q-…` quests (taken ones included) are no longer restarted, its asks no longer list, and the owner says the words again; the old files stay on disk to delete. An old home's in-flight lines are held and resumed by nothing (the ledger names no open session for them), so land with no session in flight. An agent's run inside a session is called a part (段) in the owner's words, never a session.
- A run becomes the session's `land` act (the kernel route's slice 6, landing (c), D399, `docs/rebuild/27-session.md`): a session takes its own copy at its start (`IDelivery.LineOf` names the declared line) and returns it at its exit, and `IDelivery.LandAsync(session, repo, commit)` replaces `StartAsync` and `SubmitAsync`; a landing's log (`delivery/landings/<id>.jsonl`) begins at the first commit with `land {repo, line}` and a session that never commits has none, so stopping it is a no-op. `Taken` (its `quest` and `branch` were the log's name), `Returned`, `Step.Build`, `Step.Return`, `ReturnAsync`, the run's `Freed` and the line's `retaken` are gone; `Step` is `Prove`, `Land`, `Red`, `Done`, `Stopped`, a red shows as the landing's end, and the card "Waiting for the builder's commit" is gone. `run_check` runs in the path the session passes. Old landing logs (first fact `taken`) are not landings: no look acts on them, no timer or row is made for them, and they stay on disk for the developer to delete. A session returns its copy before it closes its quest (a failing close holds no slot), tidies from the line its `started` records (a new field) and ends its watch of its landing when it is over; Copies gives a holder that takes the same branch again the slot it holds, so a retried start takes no second slot; a commit names its repository and a landing refuses another.
- One id for a piece of work (the kernel route's slice 6, landing (a), D399, `docs/rebuild/27-session.md`): `SessionId` (`s-<8 hex>`, minted by Work) replaces `QuestId`, `RunId` and `LineId`; a session's log is `sessions/<id>.jsonl`, its landing `landings/<id>.jsonl` (under `delivery/`), and its branch and its copy's holder are the id. `Actor.Session` is that id (`ActorScope.Line` became `ActorScope.Session`, `Actor.Line` and `Mint`'s inherit flag are gone: a hand-over part and a helper are minted with the session's id), `Started` lost `quest`, `run` and `branch`, and `MakersOfRun` went. Stored data of the earlier shape is not read: the old line logs (`lines/lines/`) and landing logs (`delivery/runs/runs/`) stay on disk unread, and a home's old ledger is still read, so a quest it holds taken would start again as a new session: it lands with no session in flight. A landing's log is now `delivery/landings/`.
- Every question Work holds opens its own `review` request, and every asker (a line's grant, stall, place, transient and `say`, the panel, a role outside any line, intake) hears the answer as that request's reply (D399, `docs/rebuild/27-session.md`, landing 0): `IWork.AskAsync` returns the question's id with its request's, a line's `Requested` and `say` call name the request so a restart reads the reply again, and `AnsweredAsync`, `TakeAnswerAsync`, the asker's receipt and the question's own deadline timer are gone (the request's term is the deadline, and `taken` means withdrawn only).
- A rhythm clean-up after the checks bus: a no on a check is red, mapped once in Work whoever answers and through whichever channel; a review the bus times out stays timed out; a bus retry never delivers a later fact before the parked one; a line withdraws its asks as soon as its landing is seen; a press that stops a run or a line, and the turn a word at a level stops, are recorded under the actor who pressed, and a level is the act `interrupt` the gate decides (root holds it); a review is told by its attribute and not by the name "reader"; each act is checked once per press; "gate" for a check and `Answerers` are gone (`Work.Reviews`).
- Every check Delivery waits on is one bus request of kind `check`, bound to its tree or change (D398, `docs/rebuild/26-checks.md`): Delivery opens and ends it, its answerer, deadline, outcome, findings and tier are the request's and its reply's, and its own record is the one fact `Requested`. A check not given (refused, timed out, broken after three tries, a reader nobody is seated for or whose makers are unknown) is root's card at once, with no other answerer tried first; a reader is its own session and a reply from a maker's session is never a pass. A review (a role's or the owner's of a landing, a landing's decision) is a request Work opens and ends, so `IAnswerers` became `IReviews` and the receipts (`answers`, `taken`, `TakeOwedAsync`, `Asked`, `Answered`, `Response`) are gone: after a kill a run reads the reply again, an open check is ended broken and asked again, and a superseded candidate's or an ended run's open requests are withdrawn.
- One `checks` list in `daoris.json` in place of `gates` and `delivery.readers` (D398, `docs/rebuild/26-checks.md`): a check is a command (`run`, keyed by the tree) or a role whose seat reads the change (`role`, keyed by the change), and "gate" means the permission Gate alone. A declaration in the old form is refused with a sentence naming `daoris apply`; `daoris apply` and the set-up's Apply rewrite it once. The reader is the agent of the seat the role is cast to, and `AgentInfo.Family`, the set-up's family picker and `DeliveryOptions.Agents` are gone. The set-up asks "Changes are read before they land" (yes or no) and warns where nobody is seated as the reader. The bus half (a check as one request) follows (`CHECKSBUS1`).
- No owner or guest, only the permission and the right to hand it on (D397, `docs/rebuild/25-grants.md`): every check of who the caller is became "does the caller hold this act?", asked of the Gate (`operate`, `configure`, `grant`, `answer`, `close`, `plugin.switch`, `plugin.accept`). Root holds every act and no deny stops it; anyone else holds one only by a rule, and a role holding `grant` writes rules only for acts it holds, at places within its own. Every refusal says the caller has no permission for the act, in both languages, and the words that said only the owner are gone.
- A rhythm clean-up after four kernel-route slices: a close with nothing landed needs the owner's actor, carried from the press on the line's row through Lines to Work (the check compared a string Lines itself supplied), and Lines refuses a Finish from any other channel, a requirement is a check or a review by an attribute set where the requirements are made (`Need.Review`), so a role's review keeps its yes across a merge and is drawn as a review; a line reads its quest from the ledger, and the anonymous `rows` reads each unit's feed up to where it would wait, with no timer and never the owner's window; a casting file the strict reader refuses still gives its numbers as Settings shows them; a held process's pumps are given five seconds after its end; the builder is no longer told a commit trailer (nothing in production set it); the dead options, aliases, `NobodyAnswers`, `ILines` and the second seat table, place resolver and doctrine runner go.
- A line's own asks (a stall, a part that could not open, a provider that kept failing, a builder's `say`) and a builder's grant to the owner go through Work's one question, as the permission ask already did (the kernel route's slice 4, `docs/rebuild/24-asks.md`): `ISupervision`, `NobodySupervises` and `SupervisorQuestions` are gone, and the line's four ask facts are one `Requested` and one `Replied`. A holder that fails to answer makes its question the owner's at once; nobody above it is asked in its place.
- A builder's `ask_part` (the `quest` tool, the kernel route's slice 3, `docs/rebuild/23-part.md`) is one request and one reply on the bus: its act is `ask.part`, a part that would close a cycle is refused, and how it ended (the landed reference, or why it was given up) reaches the asker as its next word, across a restart. `LinkAsync`, `Linked` and `LinesOptions.StartQuest` are gone; `RequestEnd` is `Reply` with its evidence.
- The gate has the kernel route's words and a ledger (D396, `docs/rebuild/21-gate.md`): `Pdp` is `Gate`, a statement is a `Rule`, a request a `Call`; acts are the verbs `land`, `ask.quest` and `run` (the ten acts nothing enforced are gone from the rules and Settings, and so are the `daoris:` prefix and the two forms); a rule may name a role for any act; the effects are allow, ask (a role or the owner answers) and a new deny, which refuses with no question and never refuses the owner's press; and every decision but a plain allow of a command is a `decided` fact. The window says Permissions, Rule, Act. `policy.json` changes shape with no reader of the old: a home starts from the starting rules and the grown answers are given again.
- A role at a place and who fills it is one record and one port: `Seat` and `ISeats` (the kernel route's slice 2) replace `Holder`, `Casted`, `Seated`, `CastSeat`, `CastRow`, `CastOffer`, `MachineCasting`, `DeskSeat`, `ICasting` and `ICastSetup`, with no change to `casting.json` or to what a seat does. A workspace is a *group* (分组), not a *room*, in the code, the policy card's scopes (`always-group`) and the window's words.
- Separation of duties is written once (`Separation.Allows`, D395): neither a check (of a result) nor a review (of a request) is answered from a session that made the work, a hand-over or a helper keeping its part's session; a run's makers are the parts of the line that holds it, and a check of a run whose makers are not known is the owner's; a Review statement on a landing is enforced as a requirement; Delivery's readers follow the declaration alone, and set-up's family warnings are gone.
- Cleanup of what nothing used: Copies no longer saves or restores on request (return, settle, switch and discard still write saves) and no longer
  walks a slot's files for a byte budget nobody set; the plugins' own owner check is gone (the host's verbs and the views' seat make it); the agent
  door has no allow-for-the-run verdict, and a question to an agent goes through `IInquirer` alone, Delivery's reader included; Kernel lost
  `EndStrays`, the job's `Holds`, `LinePeer.Notify` and the fact log's `Unreadable`. A reader is now of another family than the agent the repository's
  casting names as its builder (the default builder where none is cast), a lock file names its holder's start time so a reused pid is not taken for it,
  and a composer's press runs as the actor who pressed. The repositories list is written through the kernel's file store.
- Daoris's permission rules are one policy in IAM's words, decided by a new unit, `Daoris.Access` (D394): statements of a principal, an action, a place, optional paths and an effect (allow, review by a role, owner); the strictest matching statement wins and the owner decides where none matches. It replaces the risk rows and the ask rules (`risk.json` is no longer read: a home starts again from the starting statements, written to `policy.json`). The owner's edits in Settings, the card's *Always* and the console's `policy set` and `policy remove` write at once, with no proposal and accept (`policy propose` and `policy accept` are gone), each a `statement.*` fact; the owner's own `agent update` is no longer judged. A repository's statement can no longer loosen a machine one, and a command pattern that overruns its time now applies where its statement is stricter than allow.
- Her send carries the place in view, which she is told in her turn; her composer has its own placeholder, and Settings casts her (agent and account) at the machine. The `#desk` place is gone, with its side link.

- The front desk is the Daoris assistant (D393): a role, `assistant`, cast at the machine (the casting's `desk` row is no longer read). Its tools now act when called (add a repository or an account, sign in, set a set-up value or cast a role into the draft, apply the plan) through the writers the window uses, and tell the agent what was done or the refusal; the proposal cards are gone. Its harness runs in the mode its casting row says, and its permission asks go through the one ruler and rules of a builder's ask, for the role at the machine (a rule answers, else the owner's once / always question), where all were denied before.

- A landing that changes `daoris.json` or `daoris.lock` now needs the owner, judged from its paths by the home's risk record (D392): a risk row may carry `paths`, the record starts with rows (that and the supervisor's quest publishing) the owner may change or delete in Settings, a landing's row with paths standing beside its pathless class, and the console proposes rows as picks, and the owner condition in the declaration is gone.

- The window says each card in the owner's language and local time: an evidence well is captioned by its kind even when cut (a landing's commit is no longer
  captioned as a permission request), exit and vacancy details and "who waits until when" show the time in local time, a long Chinese detail is no longer
  cut mid-sentence, and a Codex file-change ask shows its title as a line of its own. A permission ask's `cwd` counts only from Codex's `exec_command`, and a search of the
  copy's root is inside the copy.

- The builder role has one name, `builder` (`CastRoles.Builder`): a casting row, a risk rule or an actor scope written with the old role `build` is not read
  (compatible-builds); write it again as `builder`. Its harness mode is picked in set-up and Settings' Roles.
- A vacant question shows on Home and the strip, and a casting change walks it again; the owner's stop of a run sends it back to its builder; a builder's
  `done` lets Finish end a line with nothing to land; a stopped line's tidy keeps its unlanded branch and says so.

