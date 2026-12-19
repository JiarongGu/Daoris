<!-- The window design of 2026-11-19 (brainstorm uiux-window), kept as the input to wave 4's window note; the rows contract (09-rows.md) and the plan's places supersede it where they differ. A record: read it, don't edit it. -->

# Brainstorm `uiux-window`

> **History (2026-12-19).** The window design pass of 2026-11-19, a record of reasons for a window that is not in the solution. Current truth: [note 46](46-thin-window.md) and [note 51](51-surface.md).

> # Daoris's window: the purpose
> 
> - **What it is for, and who uses it.** A desktop application that runs a small software company of AI coding agents for
>   one owner. The owner sets direction and owns the outcome; agents do the work, review each other and ask the owner only
>   what is theirs to decide (direction, money, sign-ins, their releases, deleting their data). The owner works in English
>   or Chinese, on a wide desktop screen most of the day, sometimes in a narrower window beside their editor, in light or
>   dark. They come and go: hours away, then back to catch up.
> 
> - **Its parts, as the owner sees them.**
>   - *Workspaces*: groups of repositories (their own products, and a work company's several repositories).
>   - *Asks*: what the owner wants done, in their own words, with requirements they can check.
>   - *Quests*: an ask's work handed to one repository; one ask can need several repositories working together and
>     testing together.
>   - *Sessions*: one agent's conversation working in one repository, started by Daoris or opened by the owner; sessions
>     ask helpers, hand pieces to other sessions, get second opinions, and wait on each other.
>   - *Workflows*: the steps a piece of work goes through (build, review, check, pull request, release to a stage,
>     approval), each performed by an agent, a role, a connector or the owner; a step can fail and be tried again.
>   - *Agents and accounts*: several makers (Claude, Codex, DeepSeek, others), each with signed-in accounts that have
>     limits and costs; which model actually ran is always visible.
>   - *Roles*: supervisor, reviewer, release manager, credentials keeper: who answers what.
>   - *Knowledge and memory*: what each repository knows about itself, proposed by agents and kept by the owner's leave.
>   - *Connectors*: the outside systems (code hosts, issue trackers, release pipelines, mail).
>   - *Notifications*, *the install and its updates*, *settings*.
> 
> - **What the owner must be able to do, and to see.**
>   - At a glance: what is moving now, what waits on them (a question, a go-ahead, a sign-in, a release to approve), and
>     what finished while they were away, without opening anything.
>   - Answer what waits on them in one press, with enough said beside it to decide (what it is, what yes does, what no
>     does, where to look).
>   - Ask for work in their own words, attach things, and see it become quests in the right repositories.
>   - Follow one session's whole story in one place: the conversation, the steps it went through, the helpers and
>     sessions it worked with, what it waits on, what changed in the repository.
>   - Follow one ask across repositories: which part waits on which, what was tested together.
>   - See and steer accounts: who is signed out, who is at a limit, what it costs.
>   - Trust it: nothing is lost, nothing obsolete clutters, every claim says how it is known.
> 
> - **The goals, in the owner's words.**
>   - "Owner, not manager": the window asks only owner things and decides the rest.
>   - One session panel where everything about a session reads in one place.
>   - Max pace: the company keeps moving while the owner is away; the window makes catching up fast.
>   - Calm and legible: dense enough for many sessions, never noisy; obsolete things go.
>   - Every screen in English and Chinese, light and dark, wide and narrow.
> Design the window from this brief alone: its information architecture (screens and how the owner moves between them), each screen's layout and states, the design language (type, colour, density, motion) and the component library it needs. One design, written as a file.

Packet `sha256:e486c4e133d7d8048741ca86bf332187f619330f85724551df537a2679b2e9c7`, the same file in every pass's room.
Ranked by the synthesis: the rank is its claim, and agreement is shown as a count, never as a rank.

Pass `g1`: role brainstorm, choice 1, model claude-fable-5-2, claude-haiku-5-5.

Pass `g2`: role brainstorm, choice 2, model gpt-6.1-sol.

Pass `s1`: role brainstorm, choice 1, model claude-fable-5-2, claude-haiku-5-5.

## 1. The shell: a rail of few places, list and detail panes, and a workspace scope that defaults to All

A rail with the workspace switcher and about five places (Desk or Home, Asks, Sessions, Company, then Knowledge or Settings), a list pane and a detail pane or drawer. Narrow windows show one pane with a breadcrumb back. Every object has one address; Back restores scroll and drafts; one search reaches anything in either language.

Why here (the synthesis's words): The question asks first for the information architecture, and this is it: every other group hangs on these places. Fully reversible, since the places are views over the same objects. The two members differ on where Knowledge and Settings sit, on a persistent top bar, and on breakpoints (1280/840 against 960/720); the one design file has to pick.
Named by 2 makers:
- P1, by `claude-code-acp` (maker Anthropic, pass `g1`): One shell, three panes: a rail (workspace switcher, then Desk, Asks, Sessions, Company, Knowledge), a list pane and a detail pane; narrow windows show the same panes one at a time. — effort large, risk medium, reversible yes, confidence medium
- P2, by `codex-acp` (maker OpenAI, pass `g2`): Use a workspace-scoped shell with Home, Asks, Sessions, Company and Settings; preserve one navigable story from ask to quest to session. — effort unknown, risk medium, reversible yes, confidence high

## 2. Home (Desk): Waiting on you, Moving now, Finished since you left, readable without opening anything

Home is three sections in fixed order. Waiting on you holds owner decisions only. Moving now gives one line per active session: repository, step, actual model, who moves next. Finished since you left is a digest by ask against the last acknowledged visit. Rows never reorder; the only count is owner items. Narrow: three tabs.

Why here (the synthesis's words): Answers the brief's first need, the glance, and the catch-up after hours away, more directly than any other screen. Reversible: 'Caught up' only moves a marker. It ranks under the shell because it needs a place to live, and above the session panel because it is what the owner sees first and most often. It rests on Daoris knowing when the owner was last present.
Named by 2 makers:
- P3, by `claude-code-acp` (maker Anthropic, pass `g1`): Desk, the home screen: three bands in fixed order (Waiting on you, Moving now, Finished since you left), every row readable and answerable without opening anything. — effort medium, risk medium, reversible yes, confidence high
- P4, by `codex-acp` (maker OpenAI, pass `g2`): Make Home a quiet return-to-work briefing: Needs you, Moving now and Since you left, with decisions fully explained in place. — effort unknown, risk medium, reversible yes, confidence high

## 3. One session panel: fixed header, workflow steps, and a single story in time order

The same panel opens wherever a session is named. Header: repository, agent, account, the model that actually ran, state, and what it waits on. A step rail shows each workflow step, its performer and attempts. One stream interleaves messages, folded tool runs, helper threads, handoffs and changes, with filters and diffs in place.

Why here (the synthesis's words): A goal the owner states in their own words: everything about a session in one place. Both members agree closely, and the panel only reads a session's record and sends messages the owner could already send, so it reverts cleanly. Medium risk: it depends on every kind of event carrying a time that puts it in one order.
Named by 2 makers:
- P8, by `codex-acp` (maker OpenAI, pass `g2`): Make the session panel the complete, continuous account of one agent's work, including collaborators, workflow and repository changes. — effort unknown, risk medium, reversible yes, confidence high
- P9, by `claude-code-acp` (maker Anthropic, pass `g1`): One session panel: a fixed header, a workflow step rail, and a single story stream where conversation, steps, helpers, handoffs and repository changes interleave in time order. — effort large, risk medium, reversible yes, confidence medium

## 4. Design language: one bilingual type scale, neutral surfaces with one accent, state as colour plus glyph plus word, two densities, motion only on state change

System sans with the platform's Chinese face on one grid; monospace for code; emphasis by weight. Neutral surfaces, one accent for what can be pressed, state colours each paired with a glyph and a word, 4.5:1 contrast in both themes from shared tokens. Two row densities, borders not shadows, 120 to 180ms motion, reduced motion honoured.

Why here (the synthesis's words): One of the four things the question names, and the lowest risk of all: tokens are one layer and revert without touching structure. It ranks below the screens because it says how things look, not what the owner can do. The members disagree on numbers the file must settle: 13 or 14px body, 32/26 or 36/44px rows, a 4 or 8px grid.
Named by 2 makers:
- P13, by `claude-code-acp` (maker Anthropic, pass `g1`): Design language: one type scale for Latin and Chinese, neutral surfaces with one accent and five state colours, two densities, motion only on state change, shared light/dark tokens. — effort medium, risk low, reversible yes, confidence medium
- P14, by `codex-acp` (maker OpenAI, pass `g2`): Use a restrained bilingual visual system that keeps decisions and dense work readable across wide, narrow, light and dark layouts. — effort unknown, risk low, reversible yes, confidence medium

## 5. The decision card: one fixed anatomy for every owner item, answered in one press on a verb-named button

Only the brief's five kinds become a card: direction, money, sign-in, release approval, deleting data. Each states the question, what each answer does, where to look and who asks. Buttons carry the verb and execute once; answers that cannot be taken back say so and take a held press; a stale question withdraws itself. A role decides the rest.

Why here (the synthesis's words): Answers 'one press, with enough said beside it' and 'owner, not manager' more exactly than any other group, and P4's own decision cards agree with it. It ranks here and not higher because it is the only group whose use cannot be recalled: a release approved, money spent or data deleted stays so. The design reverts; the answers given through it do not.
Flagged hard to reverse (Daoris, from the fields)
Flagged risky (Daoris, from the fields)
Flagged hard to reverse (the synthesis: Removing the card does not recall answers given through it. A release approved, money spent or data deleted remains, whatever happens to the screen.)
Flagged risky (the synthesis: One press on an irreversible act is the design's sharpest edge. It leans on three unproven things: that every asker can supply what yes and no do, that a ten-second hold-back is possible, and that the five kinds are the whole list of what may reach the owner.)
Named by 1 maker:
- P5, by `claude-code-acp` (maker Anthropic, pass `g1`): The decision card: one fixed anatomy for every owner item (what it is, what yes does, what no does, where to look, who asks), answered in one press on a verb-named button. — effort large, risk high, reversible partly, confidence medium

## 6. Asks: a composer that proposes quests per repository, and an ask page of requirements, repository lanes, waits and joint tests

One text box takes the owner's words in either language with attachments and answers with a requirements checklist and the quests it would open, one per repository, to start or edit. The ask page shows each requirement with its evidence, a lane per repository with named waits, and joint tests naming the revisions tested together.

Why here (the synthesis's words): Covers two of the brief's needs: asking for work and following one ask across repositories. The screens revert, but quests started from a draft have opened sessions and may have changed repositories, so use is only partly reversible. It also assumes Daoris can propose a split before any work starts, and that requirements can each be tied to evidence.
Flagged hard to reverse (Daoris, from the fields)
Flagged hard to reverse (the synthesis: Quests started from a composer draft open sessions and may change repositories. Those are withdrawn ask by ask; removing the screen does not undo them.)
Named by 2 makers:
- P6, by `codex-acp` (maker OpenAI, pass `g2`): Give Asks an outcome-first workspace with repository quests, dependency tracking, shared checks and inspectable workflows. — effort unknown, risk medium, reversible yes, confidence high
- P7, by `claude-code-acp` (maker Anthropic, pass `g1`): Asks: a composer that turns the owner's words and attachments into a proposed split into quests per repository, and an ask page mapping quests, their waits and joint tests. — effort large, risk medium, reversible partly, confidence medium

## 7. Trust rules and the component library: every claim shows how it is known and how fresh; obsolete items withdraw to History; a closed set of components with all states

Each fact carries a source mark (observed, reported, claimed or inferred, set by the owner) with its time; a newer revision marks older checks outdated. History is append-only; superseded and seen items leave live screens with a line saying why. A closed component set defines every state in both languages, themes and widths.

Why here (the synthesis's words): The component library is named in the question and 'every claim says how it is known' is in the brief, so this is required. It ranks low on the tie-breaks: it is the largest effort, it needs Daoris to tell what it observed from what it was told, and a withdrawal rule that hides something still live is a quiet failure. The members name the source values differently and must be reconciled.
Flagged hard to reverse (Daoris, from the fields)
Flagged hard to reverse (the synthesis: History lines written while the rules ran remain, and an item hidden by a wrong withdrawal rule has to be restored by hand from History.)
Flagged risky (the synthesis: A rule that removes things from live screens can hide an item that still needs the owner. The proposals rest on withdrawal never deleting; that has to hold in every case.)
Named by 2 makers:
- P15, by `claude-code-acp` (maker Anthropic, pass `g1`): Trust rules and component library: every claim shows how it is known and how fresh; obsolete items withdraw to History; a closed set of components and states builds every screen. — effort large, risk medium, reversible partly, confidence medium
- P16, by `codex-acp` (maker OpenAI, pass `g2`): Build a shared component library around evidence, durable history and explicit states so every screen makes the same trustworthy promises. — effort unknown, risk medium, reversible yes, confidence high

## 8. Company and Knowledge: accounts with limits and costs, roles, workflows, connectors, notifications, install and settings, and per-repository knowledge

Accounts by maker: signed in or out, limit and reset time, spend, running sessions, models actually served; unknown shown as unknown, never zero. Roles is a table of who answers what. Connectors show health and dependents; updates show what they change. Knowledge per repository lists proposed, kept and superseded entries, off the Desk.

Why here (the synthesis's words): Covers 'see and steer accounts' and the rest of the brief's parts, so nothing is missing from the design. Ranked last because these are the places visited rarely, the three members cut the same ground three ways, and what the owner does there persists after any revert: an account paused, a ceiling set, a role reassigned, a knowledge entry kept or declined.
Flagged hard to reverse (Daoris, from the fields)
Flagged hard to reverse (the synthesis: The owner's acts on these screens outlive the screens: a paused account, a spending ceiling, a reassigned role, a disconnected connector or a kept knowledge entry stay until changed back by hand.)
Named by 2 makers:
- P10, by `codex-acp` (maker OpenAI, pass `g2`): Treat agents, accounts and roles as the company's capacity and responsibility controls, with model identity visible wherever work runs. — effort unknown, risk medium, reversible yes, confidence medium
- P11, by `claude-code-acp` (maker Anthropic, pass `g1`): Company and Knowledge: an Accounts board (signed in, limit, cost, model per account), tables for Roles, Workflows, Connectors, Install and Settings, and Knowledge per repository. — effort large, risk medium, reversible partly, confidence medium
- P12, by `codex-acp` (maker OpenAI, pass `g2`): Provide focused operational screens for Knowledge, Connectors, Notifications, installation and Settings without crowding the work surface. — effort unknown, risk medium, reversible yes, confidence high

## What the passes would need that the packet lacks

- The platform and rendering the window runs on (native or web view), which fixes fonts, held presses, operating-system notifications and the true minimum width.
- Which owner answers can be taken back after pressing (release, spend, delete, sign-in), and for how long, so Undo and held presses are placed truthfully.
- The usual scale: workspaces, repositories, concurrent sessions and waiting items at once; it sets density, grouping and whether one line per session fits.
- What Daoris observes itself versus only hears from an agent or connector (tests, merges, model identity, cost, limits), which decides what a source mark may say.
- Whether the owner may redraw what is theirs to decide (take a kind back, hand one to a role), and whether Chinese means Simplified, Traditional or both.
- Which actions and spending limits are preauthorized, who may approve each release stage, and what may continue while the owner is away?
- Expected workspace, repository and simultaneous-session counts, plus the minimum supported window size and desktop operating systems.
- Chinese variant and localization expectations; accessibility requirements and any owner preferences for density, contrast or input methods.
- Required connectors, account usage/cost signals, evidence availability, offline behavior and freshness guarantees.
- Retention, privacy, memory approval, deletion and update/restart policies, including recovery expectations after interruption.

## The comparison

The comparison reader's claim, never a decision: each question below is the owner's, and its answer is recorded as one.

**Route:** Rebuild a part. Write the one design file from these eight groups, then build only the Desk with its decision card, as a view over the records Daoris already keeps, beside the current window. The shell's three-pane layout is adopted from familiar prior art; every other screen waits on the trial.

The packet carries the brief and no sources, so nothing here was checked against the window that exists, and the proposals were written the same way. That argues against a whole rebuild on unverified assumptions, and against 'evolve' when no current screen was read. The Desk is where the brief's first needs meet: the glance, the one-press answer and the catch-up. It is a read view plus answers the owner could already give, so it reverts cleanly. It also tests assumptions the other groups share: that Daoris knows when the owner was last present, that every question arrives with what yes and no do, and that only five kinds of thing reach the owner. The two proposal sets agree on structure almost everywhere. They differ on numbers (13 or 14px body, 32 or 36px rows, breakpoints) and on where Knowledge and Settings sit, which one trial screen settles cheaply. The irreversible weight is in the answers, not the screens, so the held press and the withdrawal of stale questions belong in the first trial.

**What would flip it:**

- The current window already shows what waits, what moves and what finished on one screen, and the owner answers from it without opening anything: then evolve it and spend the effort on the session panel instead.
- Questions reaching the owner today carry no line for what yes does and what no does, and askers cannot supply one: then the decision card cannot be built first; start with the session panel.
- Daoris does not record when the owner was last present, or outcomes carry no time: then 'Finished since you left' cannot be drawn and the Desk loses a third of its purpose.
- Active sessions in ordinary use number in the hundreds, not tens: then one line per session fails and Moving now must group by ask before any trial.
- The current window cannot swap colour and density tokens at run time: then the design language is a rebuild of the rendering layer and should come before any screen.
- The current window's component kit already covers rows, cards, tables and a diff in both themes: then adopt it and restyle with tokens, not write a library from nothing.

**The trial,** written before it starts: on The Desk (home) with the decision card in its Waiting on you band, shown beside the current window for one workspace., against Recorded on the current window over a week of ordinary use: the time from the owner's return to the last waiting item answered; the number of screens opened per answer; the number of items that reached the owner outside the five kinds; the number of answers given on a question that had already changed..

Kept if:

- At least nine waiting items in ten are answered from the Desk without opening another screen.
- The time from return to the last answer is lower than the baseline.
- No answer is executed twice and none lands on a question that had already changed.
- Nothing outside the five owner kinds appears in Waiting on you.
- The Desk reads correctly in English and Chinese, in light and dark, at the wide width and at the narrow one beside an editor.

Retired if:

- The owner opens the session or the ask before deciding on more than a third of items: the card does not say enough.
- Cards regularly arrive without a line for what yes does or what no does.
- The 'since you left' line is wrong or missing because the owner's presence is not known.
- An irreversible answer (release, spend, delete) is given by mistake even once.
- Moving now runs past one screen in ordinary use and the owner stops reading it.

**The owner's questions:**

- `Q1` Is there a current window whose screens must keep working while this design lands? Yes: The Desk is built beside it and screens are replaced one at a time, each behind a switch. No: The design file can be built in its own order, shell first, with nothing to keep alive. Where to look: The installed application and its present screens; the packet carried no description of them.
- `Q2` Are direction, money, sign-ins, your releases and deleting your data the complete list of what may reach you? Yes: The decision card allows exactly five kinds and everything else is decided by a role and shown as decided for you. No: The card needs an open kind, and the rule that keeps the Waiting band small has to be written another way. Where to look: The brief's first bullet, and a week of the questions agents actually asked you.
- `Q3` Should release, spend and delete answers take a held press on the card, with no confirmation dialog? Yes: One press stays true for every card, and the button itself says it cannot be undone. No: Those three kinds open a confirmation step, and 'one press' holds only for answers that can be taken back. Where to look: P5's rationale on held presses, and how you approve releases today.
- `Q4` Should the home screen default to all workspaces, mixing your own products with the work company's repositories? Yes: Nothing waiting hides in another workspace; every row carries its workspace label. No: Home opens on the last workspace used, and the switcher carries a count of what waits elsewhere. Where to look: P1 and P2, which both propose All as the default scope.
- `Q5` Is Knowledge its own place in the rail, apart from Company? Yes: The rail has Desk, Asks, Sessions, Company and Knowledge; Settings moves inside Company. No: Knowledge sits under Company with accounts, roles and connectors, and Settings takes the fifth place. Where to look: P1 against P2; how often you read or correct what a repository knows about itself.
- `Q6` Does Chinese mean Simplified Chinese only? Yes: One Chinese face and one set of strings; the type scale is checked against it alone. No: Traditional needs its own face, strings and review, and the type work grows. Where to look: P13 and P14 both assume Simplified; your own system language and readers.
- `Q7` Is the narrowest width you use beside your editor under about 720px? Yes: The one-pane layout with a breadcrumb is the main narrow design and must carry every decision in full. No: The icon rail with two panes is enough at 840px and up, and the one-pane layout is a fallback. Where to look: Measure the window as you place it beside your editor; the proposals name 840 and 720 as breakpoints.
- `Q8` Should the operating system notify you only for owner items and stopped work, with knowledge proposals kept off the home screen? Yes: Notifications stay rare and batched in quiet hours; knowledge proposals wait in a quiet list. No: More kinds of event notify, and the rule for what counts as noise has to be set by you per kind. Where to look: P11 and P15, and your current notification settings.

## Passes

- `g1` generate on `claude-code-acp` (maker Anthropic, account acct-56015909): answered
- `g2` generate on `codex-acp` (maker OpenAI, account acct-e252fa2f): answered
- `s1` synthesize on `claude-code-acp` (maker Anthropic, account acct-56015909): answered
