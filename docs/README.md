# Documentation router

Find a document here. The original rebuild established the layers (D4, D21). The current work starts from
the purpose and takes one complete responsibility at a time (D42). Paths are relative to this file.

## Start here

| Document | Purpose
|---|---|
|`../AGENTS.md`|The brief every session started in the checkout reads: the doctrine's help and this repository's own way of working
|`purpose.md`|What Daoris is for: the purpose and the eleven goals the person confirmed (D38)
|`../ROADMAP.md`|The responsibilities in order, the next ones, the run that proves each, measures and earlier evidence
|`../TASKS.md`|Open work: the units' board and the open rows
|`../README.md`|Landing page
|`repository-settings.json`|This repository's `builder` and `reader` roles in Daoris's settings (D39): their casts and standing text. To register the repository, save a repository scope named for it from Settings (or the console's settings press) with its `repositoryFolder` and, optionally, `mainLine` and `workspace`; it is written to `settings/repositories/<name>.json` in Daoris's home and in force at once. Put a pinned account, `roles.<role>.cast.account`, in that scope too, never in the tracked file (note 39)
|`areas/doctrine.md`|The doctrine command: `daoris apply` and `daoris check`
|`areas/glossary.md`|One word, one thing: the code's decided names, the kept words and why (D19)
|`../examples/README.md`|How to write, install and remove a plugin, with an example of each kind; and two example repositories adopted by the same command in a test

## The rebuild's design notes (`rebuild/`)

One note per slice, numbered as written (by unit and wave before D21). A current note is the contract of its slice until its area document is written in `areas/`; the table
below lists every current note, by subject. The order of the work is `../ROADMAP.md`'s alone; a route (slice order) inside any note, a current one included, is history. A note marked history
(next section) describes code that is not in the solution: read it for its reasons, never as a contract. A note says how something works in this tree. Whether that has landed on
`main` or is still on trial is [the archive](task-archive.md)'s to say.

| Note | Subject
|---|---|
|`rebuild/36-microkernel.md`|**Start here for the kernel**: the microkernel, its mechanism, the record's versions and the layers that supply policy (D20)
|`rebuild/00-loop-kit.md`|How a slice is built, checked and landed
|`rebuild/12-doctrine.md`|The doctrine command's slice: its purpose, proofs and cut-over (D6); its contract is `areas/doctrine.md`
|`rebuild/33-map.md`|Map: which repository depends on which, with evidence
|`rebuild/37-platform.md`|Hal, the platform layer (D22)
|`rebuild/38-hal-service.md`|The Hal service on the bus (D24)
|`rebuild/39-configuration.md`|Configuration: settings become attributes, rules and groups (D25)
|`rebuild/40-bus.md`|The bus, read not delivered (D26)
|`rebuild/41-runtime.md`|The agent runtime and the driver interface (D27)
|`rebuild/42-claude-driver.md`|The Claude Code driver (D28)
|`rebuild/43-once.md`|Once per consumer group (D29)
|`rebuild/44-limits.md`|Continuing work at a provider limit (D30)
|`rebuild/45-codex-driver.md`|The Codex driver over app-server (D17, D28)
|`rebuild/46-thin-window.md`|The thin window: its messages, the Host, its lock, opening the record and the lifetime (D32)
|`rebuild/47-run-settlement.md`|Run settlement (D33)
|`rebuild/48-first-use.md`|First use with a signed-in Codex account
|`rebuild/49-layer-5.md`|Programs, plugins and the work flow from the board to a proven landing: Copies, Delivery, Work, Map (D34, D35)
|`rebuild/50-admission.md`|Measured admission (D16, D36)
|`rebuild/51-surface.md`|Layer 6, seeing and stepping into the agents' work from a session: the full window, console, component specification and slices (D37)
|`rebuild/52-real-run.md`|The real runs through the console: two changes from words to a landing, their step-ins and the defects they found
|`rebuild/53-press-seat.md`|The seat a press came through, recorded beside its author (D40)
|`rebuild/54-layers.md`|The layers, inside out (D21): what each took in and its state, the actors, and how the rebuild began
|`rebuild/55-own-work.md`|This repository's own work through the console (S3), three runs, the third landed, and S4's build so far, three runs: their step-ins and the next build list placed against the steps
|`rebuild/56-sustained-use.md`|The earlier S4 attempt, including the bounds, staffing and landing cases
|`rebuild/57-renewal.md`|One request across agents, with an amendment, independent judgement and recovery outside a repository (D42)
|`rebuild/58-team.md`|How a lead asks other projects for help and brings the answers back (D43)
|`rebuild/59-handover.md`|How agents pass unfinished work across makers and keep answers with the request (D44)
|`rebuild/60-continuity.md`|Who continues interrupted work, how accounts share demand and how quiet work becomes visible (D45)
|`rebuild/61-learning.md`|How one assignment teaches another, who receives each version and how to correct it (D46)
|`rebuild/62-correction.md`|How an authorised colleague corrects a shared instruction or directs delegated work (D47)
|`rebuild/63-across.md`|How a team carries one request across projects with different delivery requirements (D48)
|`rebuild/64-initiative.md`|How the team starts from a request and chooses whom to involve (D49)
|`rebuild/65-origin.md`|How an authorised team creates a local project and finds it again (D50)
|`rebuild/66-materials.md`|How a team carries the original text through an assignment, replacement and independent reading (D51)
|`rebuild/67-recall.md`|How a new team finds and checks earlier work in its project (D52)
|`rebuild/68-unfinished.md`|How a question survives a restart and one answer gets the card finished (D53)
|`rebuild/69-whole.md`|Where shared work, agent instructions and the name a person sees belong (D54)
|`rebuild/70-scale.md`|What rooms and checkouts share, and which repeated work the desktop and tests can drop (D55)
|`rebuild/73-ports.md`|How a third provider can take a reading and how the system supplies paths and variable names (D58)
|`rebuild/72-drivers.md`|Where a provider and platform enter the program and how starter roles choose providers (D57)
|`rebuild/71-relay.md`|How a question returns to the desk and the independent reader checks the answer (D56)
|`rebuild/74-grok.md`|How a session changes hands between makers, and the Grok driver (D59)
|`rebuild/80-effective.md`|What a role asks of a maker's own tools, what a launch can keep and what is told of each act
|`rebuild/81-checkwork.md`|What the checks of this repository run, keep and need not repeat
|`rebuild/87-return.md`|Going back to a place in the window, and archiving a conversation
|`rebuild/88-plugin-displays.md`|What an extension can show in the window: the panel contract
|`rebuild/89-design-kit.md`|The window's colours, type and components, and what each is for
|`rebuild/90-results-desk.md`|Reading results beside a conversation, comparing versions and taking files away
|`rebuild/91-history.md`|Finding past work by its words and going to the very line
|`rebuild/92-branches.md`|Going on from a line in a conversation of its own
|`rebuild/92-writing.md`|One box for writing to agents: drafts, files, quotes and messages not yet read
|`rebuild/93-desktop.md`|The frame every page stands in: the list, the reading column, the pane beside it and the title bar
|`rebuild/94-reading.md`|How a conversation's record becomes what a person reads
|`rebuild/95-settings-and-extensions.md`|Settings as one page, and one door for everything that can be added
|`rebuild/96-team-experience.md`|How the task page says who is at it, what holds it up and where to step in
|`rebuild/97-context.md`|What an agent has in front of it, where each part came from and what the next one gets
|`rebuild/98-gallery.md`|Trying the desktop's page in a browser with no host behind it
|`rebuild/99-independent-ui.md`|How to try the standalone UI, follow a conversation to its outputs and connect the controls to Daoris
|`rebuild/100-plugin-services.md`|How a plugin follows, schedules, registers and intercepts as a layer of service
|`rebuild/101-results-kept.md`|How a result and its files outlast the room, and how the person takes a version or sends it back
|`rebuild/102-execution.md`|Where an account runs, how sign-in reaches it and when a session can resume there
|`rebuild/103-materials.md`|How a file reaches each agent and can be kept with the result
|`rebuild/104-recovery.md`|How the next writer learns which actions already happened and which ones need checking
|`rebuild/105-desktop.md`|How the desktop uses the independent components with the live window and its controls
|`rebuild/106-members.md`|Who the team is made of, what each member has in hand, and whose hands a task went through
|`rebuild/107-waiting.md`|What waits for the person, how each kind is answered where it stands, and why nothing is asked twice
|`rebuild/108-settings-at-work.md`|How a person changes a setting, a role, a permission or an account, and what holds a save back
|`rebuild/109-extensions-at-work.md`|How a person adds and changes plugins, and sees what each one does now
|`rebuild/110-where-work-starts.md`|How the person chooses a project, a folder or neither, and how that place reaches the agent
|`rebuild/111-drafting-a-role.md`|How an agent drafts a role from a sentence, and how the person changes and adopts it
|`rebuild/112-window-layout.md`|How the list, reading column, results and settings share one desktop
|`rebuild/113-application-menus.md`|The window menus, editing and keyboard shortcuts
|`rebuild/114-reading-a-reply.md`|Reading an answer, its steps and what needs attention
|`rebuild/115-what-a-reply-hands-over.md`|Deliveries below a reply and the list and reader beside it
|`rebuild/116-finding-a-conversation.md`|Project names, keyboard navigation and how the window remembers the list
|`rebuild/117-your-own-setup.md`|Which instructions, skills, plugins, servers and settings the agent actually brought
|`rebuild/118-asking-a-colleague.md`|Asking someone on duty, starting a colleague or a helper, and getting the answer
|`rebuild/119-coming-back.md`|How a question or a decision calls the person back to the waiting conversation
|`rebuild/120-acp-programs.md`|How an agent already on the computer that speaks ACP becomes a provider by a description
|`rebuild/121-sources-in-a-handover.md`|What a successor or a reader can check against replies and tool results
|`rebuild/122-overview-beside.md`|What the conversation or task shows beside the work and how to get to the full record
|`rebuild/123-results-at-a-glance.md`|Reading results, files, changes and the evidence behind them
|`rebuild/124-arranging-the-overview.md`|Moving, hiding and bringing back groups of information in the overview
|`rebuild/125-results-worth-a-look.md`|Which results to preview, when to read them and where to return afterwards
|`rebuild/126-context-beside-the-model.md`|Opening the model's window reading, its estimated contents and room for the answer
|`rebuild/127-compacting-by-hand.md`|Asking for room in an ongoing conversation without losing the transcript
|`rebuild/128-work-inside-a-reply.md`|Following work in progress and returning from its output to the step that produced it
|`rebuild/129-which-file-which-change.md`|Recognising files, tracing changes and keeping a place in a growing list
|`rebuild/130-model-window.md`|Reading the active model's context capacity independently of its token count
|`rebuild/131-context-details.md`|Showing a driver's breakdown of the current window alongside Daoris's own estimates
|`rebuild/132-reading-back.md`|Telling whose words are whose, going through a long answer by its parts and finding a turn's results at its end
|`rebuild/133-looking-through-what-was-made.md`|One reader for the outputs beside a conversation and the results column, with previews in the list
|`rebuild/134-projects-at-the-left.md`|Begin with the assistant or a project, give work to another project and follow its answer home
|`rebuild/135-rooms-and-replies.md`|Hand work out from a direct conversation, address a room in its project and receive each reply there
|`rebuild/136-following-work.md`|Find a reply and its files beside the conversation that asked for them, follow a nested task, and refresh only the relevant repositories
|`rebuild/137-conversation-and-place.md`|Keep a conversation in place as projects reply and follow files on Windows, WSL and network shares
|`rebuild/138-chosen-folders-and-conversations.md`|Use a chosen Git checkout across ownership boundaries and read replies, sources and files without leaving the conversation
|`rebuild/139-wsl.md`|Build the WSL package separately and pass one checkout between systems
|`rebuild/140-packages.md`|Find the core and independent packages, run one package's tests or consume its build
|`rebuild/141-package-boundaries.md`|Decide what to reuse independently and what stays with the host
|`rebuild/142-independent-consumers.md`|Give an agent a readable document or connect a new driver through packages
|`rebuild/143-drivers-and-formats.md`|Use a built-in driver, supply a plugin format or share a document with chat
|`rebuild/144-extension-consumers.md`|Build and install services and panels outside this checkout
|`rebuild/145-accounts.md`|Discover accounts, sign in and read an allowance in a host with no scheduler
|`rebuild/146-repositories.md`|Read, compare and change repositories through one package and use ordinary rooms without Git
|`rebuild/147-one-line-for-an-output.md`|Find and open the same results in a conversation, the overview and the outputs panel
|`rebuild/148-ending-programs.md`|Start programs through the Windows process package and wait for their descendants to exit
|`rebuild/149-following-what-you-gave-away.md`|Follow work across projects, answer in the original conversation and see which results came back
|`rebuild/150-what-the-person-said.md`|Find the person’s original words in a conversation and see what they changed or withdrew
|`rebuild/151-companions.md`|Work with a named companion across roles and projects, and hand a part to a colleague
|`rebuild/152-several-in-one-chat.md`|Ask several companions together and follow up with one or more in the same conversation
|`rebuild/153-what-changed-their-mind.md`|See whose words a lesson came from, read what was said around them and carry both to later work
|`rebuild/154-wsl-files.md`|Run, link, save and clear the files of a project kept in WSL, and see what stays different on a drive
|`rebuild/155-following-lines.md`|Follow the branches of many repositories, and read many files where only Git can
|`rebuild/156-usual-companions.md`|Choose usual companions for a place, ask them for help and receive their results
|`rebuild/157-lesson-history.md`|Follow the same lesson history from a session, the desktop or an independent service
|`rebuild/158-commands.md`|Read, show and run commands and scripts on Windows and WSL
|`rebuild/159-who-to-talk-to.md`|Choose companions and roles for a new conversation or a task
|`rebuild/160-repositories-on-a-share.md`|Keep repositories on a network drive, by its letter or the share’s name, and try it on a share of your own
|`rebuild/161-work-facts.md`|Read who has each part of a job, what is outstanding and what has come back in another host or plugin
|`rebuild/162-a-face-for-a-companion.md`|Give a companion a picture and see them by it throughout the window
|`rebuild/163-context-package.md`|Read a conversation's sources, estimate what fits and hand the context to another agent
|`rebuild/164-project-dependencies.md`|Find which projects a change reaches using their files or the facts on the record
|`rebuild/165-mcp-tools.md`|Offer tools over MCP or use those of another program from a driver, a plugin or an application
|`rebuild/166-where-a-companion-works.md`|Give a companion work in several projects, change their duties or bring them back to the assistant
|`rebuild/167-taking-somebody-along.md`|Go on alone with somebody from a project's conversation, or keep an agent who had only a role as a companion
|`rebuild/168-asking-on.md`|Ask a colleague again with the earlier answers in view or seek an independent opinion
|`rebuild/169-following-a-question.md`|Follow a question from a conversation to the answer and back
|`rebuild/170-who-works-where.md`|Find who works in another project and as what, also when they were given it after the work began
|`rebuild/171-taking-over.md`|Keep pending questions, helpers and replies when another model takes over
|`rebuild/172-going-on-from-a-long-exchange.md`|Ask the same colleague again and again without having the past summed up each time
|`rebuild/173-another-model.md`|Change the model behind a companion in the desktop window
|`rebuild/174-entry-counts.md`|See who counted an entry and which records a summary covers
|`rebuild/175-files-already-read.md`|Keep earlier file readings available across a long exchange
|`rebuild/176-sharing-a-machine.md`|Share the computer across projects and changes of maker
|`rebuild/177-going-back-to-the-original.md`|Read the lines behind a short result
|`rebuild/178-batches-of-files.md`|Send many files with their names, versions and sources
|`rebuild/179-told-once.md`|Open another direction from the words as they stood
|`rebuild/180-files-between-colleagues.md`|Ask another project about specific versions and get files back
|`rebuild/181-long-files-in-wsl-and-on-a-share.md`|Read a long file in WSL or on a network drive
|`rebuild/182-many-files-at-once.md`|Keep a large selection together from the composer to the message
|`rebuild/183-many-files-at-once.md`|Reuse file indexes across hundreds of files and notice a new version
|`rebuild/184-starting-a-conversation.md`|Start with a conversation and find companions and roles
|`rebuild/185-back-to-work.md`|Return from Settings to the work that led there
|`rebuild/186-roles-at-work.md`|Read roles where the work will start
|`rebuild/187-session-list.md`|Browse the project and conversation list
|`rebuild/188-model-catalogue.md`|Find and choose one of hundreds of models
|`rebuild/189-native-models.md`|Learn what a Claude or Codex sign-in can run, how hard and with how large a window
|`rebuild/190-agent-models.md`|See what each Grok or ACP model can do, and get the effort that was chosen
|`rebuild/191-model-choices.md`|See what a model can do and set its effort and account
|`rebuild/192-model-window.md`|How much a model holds on the account it runs on, before and after it starts
|`rebuild/193-choosing-and-running.md`|Trace a choice from the account and project to the run and the handoff
|`rebuild/194-directed-move.md`|How a conversation goes on with a model the person names
|`rebuild/195-live-choice.md`|Change the model, effort or account under the draft
|`rebuild/196-acp-desktop.md`|Connect a desktop agent through the generic ACP driver
|`rebuild/197-independent-desktop.md`|Start with one maker and the person's own programs
|`rebuild/198-conversations-without-codex.md`|Follow a file, a draft and a handoff across makers without Codex|
|`rebuild/199-effort-in-place.md`|Keep the conversation open across effort changes|
|`rebuild/200-effort-between-turns.md`|How each driver applies and confirms a reasoning effort|
|`rebuild/201-signing-in-another-account.md`|Separate accounts, sign-in progress and retry|
|`rebuild/202-changing-effort.md`|Pick the next model and distinguish its requested and reported effort|
|`rebuild/203-browser-sign-in.md`|Connect a first account and follow a conversation through the desktop|
|`rebuild/204-the-same-writer-after-a-restart.md`|Continue interrupted work with the original writer and its open questions|
|`rebuild/205-between-conversations.md`|Send questions and file revisions between two existing conversations|
|`rebuild/206-going-on-tomorrow.md`|Return to a draft, a line or the colleague who took work over|
|`rebuild/207-a-thread-found-again.md`|Keep the same Codex thread after changing effort and reopening|
|`rebuild/208-a-report-after-restart.md`|Finish a report through two makers and follow a six-turn Codex conversation|
|`rebuild/209-answers-and-later-words.md`|Return an answer across projects and check it against the latest request|
|`rebuild/210-a-moment-of-trouble.md`|Resume after a temporary failure and keep other sessions responding|
|`rebuild/211-programs-as-in-direct-use.md`|Find personal settings, run programs and keep their results on each system|
|`rebuild/212-words-kept-and-a-window-that-returns.md`|Protect drafts during composition, navigation and renderer recovery|
|`rebuild/213-documents-that-hold.md`|Start from a fresh clone and attach Hal to a host of your own|
|`rebuild/214-one-way-to-float.md`|Place an overlay, dismiss it and return focus to the right control|
|`rebuild/215-contracts-and-assembly.md`|Which references a service needs to run, and which only its tests need|
|`rebuild/216-work-that-could-not-be-delivered.md`|Keep the checkout and the reason when checks cannot finish|
|`rebuild/217-a-setup-that-does-not-finish.md`|Keep the failing command and its last output when a checkout times out|
|`rebuild/218-limits-and-reading.md`|When to try an account again and how a Codex reader opens on Windows|
|`rebuild/219-a-model-named-at-the-console.md`|Type the maker, model and effort a conversation goes on with, and read what came of it|
|`rebuild/220-a-failure-and-a-reader-told-apart.md`|Run a failed check again on the same commit and say which tool ended a reader|
|`rebuild/221-working-across-makers.md`|A real change from the window through a different maker's reading to a verified landing, and work across file systems|
|`rebuild/222-current-result.md`|Tell which version of a result to go by once the request has changed, and why a check ended without a verdict|
|`rebuild/223-words-for-the-person.md`|What the list, Home and the box say of a conversation, and what stays between Daoris and the agent|
|`rebuild/224-handing-work-on-from-settings.md`|How a person sees, gives and takes back who can give whom work, from an empty home and without a file|
|`rebuild/225-where-words-belong.md`|Say something for this answer, the task, the project or a role, and know whom it reaches and from when|
|`rebuild/226-taking-up-unfinished-work.md`|Bring somebody new into a project, see what is unfinished there and have them go on with it where it stands|
|`rebuild/227-bringing-an-earlier-home.md`|Bring the home of an earlier build into a new folder: the command, what comes along and what it names|
|`rebuild/228-the-writer-passes-it-on.md`|How a writer passes its own task to a colleague and a direct conversation leaves the work with the new writer|
|`rebuild/229-the-next-message.md`|Keep the result and take the next queued message in the same conversation|
|`rebuild/230-when-a-session-can-finish.md`|How a correction reaches the next turn before the session submits its result|
|`rebuild/231-opening-a-group.md`|Opening a chat with several people and inviting just those who could not join|
|`rebuild/232-desktop-distribution.md`|Building and checking a Windows archive and reopening existing work|
|`rebuild/233-first-start.md`|What a person meets when the unpacked desktop has no WebView2, lacks a file or cannot show its page|
|`rebuild/234-words-from-outside-the-keys.md`|Words a program fills into a message box, which come without an input event|
|`rebuild/235-one-version-in-an-archive.md`|How an archive is held to the one Shenora version its tree declares, and how to try a candidate|

## The rebuild's old notes (history)

Each note below carries, under its title, a line marked **History**: it describes code that is not in the solution, and says where the
current truth is. A `-harvest` sheet lists the facts read out of the old product for that unit, with where each came from
(a fact found only there stays there); a `-pass` note is a review of a design before it was built.

| Note | Described
|---|---|
|`rebuild/02-agents.md`, `rebuild/02-agents-harvest.md`|Agents (drivers), the ACP transport and the makers' fact sheet
|`rebuild/03-copies.md`, `rebuild/03-copies-harvest.md`|Copies
|`rebuild/04-delivery.md`, `rebuild/04-delivery-pass.md`|Delivery, its design pass
|`rebuild/04-delivery-harvest.md`|Delivery harvest
|`rebuild/05-lines.md`, `rebuild/05-lines-harvest.md`|Lines (Sessions)
|`rebuild/06-work.md`, `rebuild/06-work-harvest.md`|Work and authority
|`rebuild/07-boundaries.md`|Two boundaries between units and the kernel
|`rebuild/08-host.md`, `rebuild/08-host-harvest.md`|The old Host
|`rebuild/09-rows.md`, `rebuild/09-window-pass.md`|The row contract and the window design pass
|`rebuild/10-real.md`|Real agents, M1.5
|`rebuild/11-actors.md`|Actors (D5)
|`rebuild/13-window.md`, `rebuild/13-window-harvest.md`|The previous window
|`rebuild/14-window-design.md`|The previous window's design
|`rebuild/15-bus.md`|The old bus, plugins and agents' talk
|`rebuild/16-setup.md`|The set-up editor
|`rebuild/17-assistant.md`|The assistant
|`rebuild/18-policy.md`|Access as one policy
|`rebuild/19-rail.md`|The right panel
|`rebuild/20-review.md`|Separation of work and review (D12)
|`rebuild/21-gate.md`|The gate's words and ledger
|`rebuild/22-seat.md`|One seat
|`rebuild/23-part.md`|A request carried to another repository
|`rebuild/24-asks.md`|One way for a line to ask
|`rebuild/25-grants.md`|Grants (D13)
|`rebuild/26-checks.md`|A check as a request
|`rebuild/27-session.md`|The session as the task
|`rebuild/28-words.md`|Words become sessions
|`rebuild/29-lifetimes.md`|Permission lifetimes (D15)
|`rebuild/30-scheduler.md`|The scheduler
|`rebuild/31-parking.md`|Parking a waiting session
|`rebuild/32-helpers.md`|Helpers
|`rebuild/34-acts.md`|Acts as data
|`rebuild/35-core-and-hal.md`|The core and Hal route of 12-08
|`rebuild/m1-pass.md`|The review at milestone M1

## The library

Read by identifier, for a reason, never to orient.

| Document | Job
|---|---|
|`decisions/README.md`|Every decision's state (live, superseded, wanted, history) and which current document cites it; generated
|`DECISIONS.md`|How decisions are written and cited
|`task-archive.md`|Deliveries and their evidence|
|`FIX-LOG.md`|Defects: cause and repair
|`../CHANGELOG.md`|Release-facing changes
|`model-roles.md`|Which model takes which role
|`entries/orca-index.md`|Orca, indexed by job: where another desktop for coding agents solved a mechanism, and where it stands here

## Before the rebuild (history)

The product before D4, its code and its documents (the dated designs, studies and evidence, the archive, the window review's
images, the adoption draft, the decisions no current document relies on, and the task archive, fix log and changelog as they
stood before the rebuild), is in the reference area outside the repository (`local/reference/`, with its index), at the
paths it had here. Anything old found later goes there too, so nothing new carries it. A decision, an archive line or a fix-log entry that names a `docs/…` path that is gone finds it there. Read
them for the reasoning behind a choice only; where they disagree with a rebuild note, the note holds.
