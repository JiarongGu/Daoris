import type { ContextWords } from "./words.tsx";

const s = (count: number) => (count === 1 ? "" : "s");

export const contextEnglish: ContextWords = {
  common: {
    save: "Save", saving: "Saving", saved: "Saved", cancel: "Cancel", close: "Close", done: "Done", edit: "Edit", add: "Add", remove: "Remove", delete: "Delete", open: "Open", retry: "Try again", undo: "Undo",
    search: "Search", clearSearch: "Clear search", clearFilters: "Clear filters", all: "All", more: "More actions", expand: "Expand", collapse: "Collapse", optional: "Optional", loading: "Loading", failed: "Could not read it",
    nothingFound: (query) => (query ? `Nothing found for “${query}”` : "Nothing matches"), tryOther: "Try other words, or fewer filters.", selected: (count) => `${count} selected`, selectAll: "Select all", selectNone: "Clear selection",
    select: (name) => `Select “${name}”`, required: "This is needed", tooLong: (over) => `${over} character${s(over)} too long`, tokens: (text) => `${text} tokens`, about: "about", unknown: "Unknown", filter: "Filter", sort: "Sort",
    grid: "Cards", list: "List", view: "Show as", you: "You", agent: "Agent", copy: "Copy", details: "Details", readOnly: "Read only", notDone: "That did not finish. Try again",
    scope: { everywhere: "All projects", project: "This project", role: "This role", task: "This task", conversation: "This conversation", path: "Some files" },
    origin: { conversation: "Conversation", person: "You said it", agent: "Agent", task: "Task", file: "File", web: "Web page", setting: "Setting", decision: "Decision", memory: "Memory", import: "Import", review: "Review" },
    revision: { created: "Noted", corrected: "Corrected", confirmed: "Confirmed", merged: "Merged", withdrawn: "Withdrawn", restored: "Restored", moved: "Moved to another scope" },
  },
  history: {
    title: "Revisions", count: (count) => `${count} revision${s(count)}`, current: "Current", first: "First version", changes: "Changes", whole: "Full text", restore: "Restore this version", restoreShort: "Restore", restored: "Restored to this version",
    empty: "Never changed", used: (count) => `${count} piece${s(count)} of work used this version`, withdrawnText: "This revision withdrew the content.", added: (count) => `${count} character${s(count)} added`, removed: (count) => `${count} character${s(count)} removed`,
    same: "The text is the same", reason: "Reason", view: "Show",
  },
  provenance: { title: "Where it comes from", empty: "No source was kept", missing: "The original is gone. Only this record is left", open: "See the original", start: "First came from" },
  rail: {
    more: (count) => `${count} more`, less: "Show less", arrange: (title) => `Arrange “${title}”`, up: "Move up", down: "Move down", hide: "Hide this group", show: "Show again", needed: "Something here waits for you. It can be hidden after that",
    hidden: (count) => `${count} group${s(count)} hidden`, ordered: "Order changed", reset: "Restore defaults", movedTo: (title, at, count) => `“${title}” moved to ${at} of ${count}`, gone: (title) => `“${title}” is hidden. Bring it back at the bottom of this column`, back: (title) => `“${title}” is shown again`,
  },
  project: {
    library: "Projects", libraryHint: "Each project has its own instructions, knowledge and memory. Its conversations start from them.", create: "New project", edit: "Edit project", search: "Search projects", tabs: "Which projects", active: "Active", pinnedTab: "Pinned",
    shared: "Shared", archived: "Archived", sort: { recent: "Recently used", name: "Name", created: "Created" }, pin: "Pin", unpin: "Unpin", archive: "Archive", unarchive: "Take out of the archive", duplicate: "Duplicate", remove: "Delete project",
    removeAsk: (name) => `Delete “${name}”?`, removeNote: "Its instructions, knowledge and memory are deleted with it for good. The app decides whether its conversations stay.", running: (count) => `${count} running`, conversations: (count) => `${count} conversation${s(count)}`,
    knowledge: (count) => `${count} source${s(count)}`, memories: (count) => `${count} memor${count === 1 ? "y" : "ies"}`, repositories: (count) => `${count} repositor${count === 1 ? "y" : "ies"}`, updated: "Updated", empty: "No projects yet",
    emptyHint: "Put something long-lived in a project. Say the instructions and hand over the material once, and every conversation has them.", emptyArchived: "No archived projects", emptyPinned: "No pinned projects", emptyShared: "No projects shared with others",
    openName: (name) => `Open “${name}”`, color: "Colour", colorName: (at) => `Colour ${at}`, name: "Name", namePlaceholder: "Give this long-lived thing a name", nameTaken: "A project has this name already", goal: "What it is for",
    goalPlaceholder: "Say the aim in a sentence or two. The agent judges by it whether something is done well", start: "Start from", createIt: "Create", saveIt: "Save", rename: "Rename", addGoal: "Write what this project is for", back: "All projects", pick: "Choose a project",
    none: "No project", noneHint: "Only general instructions and memory", current: "Current project", recent: "Recent", access: "Who can use it", accessHint: "A conversation is seen only by whoever started it, unless it is shared.", private: "Only me", privateHint: "No one else sees this project",
    team: "People in the team", teamHint: "Team members can find it and use it", invite: "Add a member", invitePlaceholder: "Name or email", inviteEmpty: "No one found", roles: { owner: "Owner", editor: "Can edit", viewer: "Can use" },
    roleHints: { owner: "Manages members and can delete the project", editor: "Can change instructions, knowledge and memory", viewer: "Can talk in it, cannot change it" }, removeMember: "Remove from the project", members: (count) => `${count} member${s(count)}`, lastOwner: "At least one owner has to stay",
  },
  threads: {
    title: "Conversations", search: "Search this project's conversations", start: "New conversation", empty: "No conversations in this project yet", emptyHint: "One started here has the project's instructions, knowledge and memory.", rename: "Rename", move: "Move to another project", moveOut: "Take out of the project",
    remove: "Delete conversation", removeAsk: (name) => `Delete “${name}”?`, removeNote: "What was learned from it stays, with its source marked as gone.", working: "Running", waiting: "Waits for you", failed: "Not finished", done: "Done", pinned: "Pinned", unpin: "Unpin", earlier: "Earlier", today: "Today", week: "Past seven days",
  },
  repositories: {
    title: "Repositories and what they need", hint: "A project may span several repositories. Those on the right depend on those on the left, so a change spreads from left to right.", add: "Add a repository", empty: "No repositories in this project", emptyHint: "A project without code needs none. With them, the agent knows what a change reaches.",
    uses: (names) => `Depends on ${names}`, usedBy: (names) => `Needed by ${names}`, independent: "Depends on no other", editUses: "Set what it depends on", usesHeading: "Which repositories it depends on", cycle: (names) => `These depend on each other: ${names}. The agent cannot tell which to change first. Take one link out.`, cycleBlocked: "This would make a circle",
    include: "Bring into the context", included: "In the context", excluded: "Not in the context", remove: "Remove from the project", removeAsk: (name) => `Remove “${name}” from the project?`, removeNote: "Only the link goes. The files on disk stay.", level: (at) => `Level ${at}`, impact: (count) => `A change reaches ${count} repositor${count === 1 ? "y" : "ies"}`,
    states: { clean: "No changes", changed: "Uncommitted changes", ahead: "Commits not pushed", behind: "Behind the remote", missing: "Folder not found", syncing: "Syncing" },
  },
  instruction: {
    title: "Project instructions", hint: "Every conversation starts with them. Say the aim, the tone, the rules and what not to do.", placeholder: "For example: written for parents who come for the first time. Short sentences, no abbreviations. Name the source of every quote.", empty: "No instructions yet", write: "Write instructions",
    unsaved: "Unsaved changes", savedAt: "Saved", shortcut: "mod+s", revert: "Discard changes", near: "Close to the limit. Long instructions leave less room to talk", over: "Over the limit. Shorten it before saving", templates: "Start from an example", templateNote: "Added at the end. What you wrote stays", issues: (count) => `${count} thing${s(count)} worth a look`,
    show: "Show", incomingTitle: "These instructions were just changed", incomingBy: (name) => `${name} saved a new version while you were editing. `, incomingNote: "Your text is still here. Look at the difference, then decide which to keep.", compare: "See the difference", compareTitle: "Yours and the new version",
    compareHint: "Struck out is what the new version has and yours does not. Green is what you wrote.", keepMine: "Replace it with mine", takeTheirs: "Take the new version", keepEditing: "Keep editing mine", applies: "New conversations use it as soon as it is saved. Running ones from their next turn.",
  },
  layers: {
    title: "Where the instructions come from", hint: "From top to bottom, the lower the more specific. When they disagree the specific one wins, unless one above is marked as fixed.", byLayer: "By layer", merged: "All together", view: "Show as",
    kinds: { managed: "Set by the organisation", person: "Your habits", role: "Role", project: "Project", path: "Some files", local: "Only on this computer", imported: "Imported file" }, locked: "Fixed", off: "Off", total: (text) => `${text} in all`, replaced: (count) => `${count} sentence${s(count)} replaced by something more specific`,
    replacedBy: (name) => `Replaced by “${name}”`, edit: "Edit", openFile: "Open file", enable: (name) => `Turn on “${name}”`, applies: (glob) => `Only ${glob}`, importedBy: (name) => `Brought in by “${name}”`, empty: "No instructions at all yet", emptyHint: "It works without them. The agent goes by its own judgement.", emptyLayer: "This layer is empty", add: "Add a layer",
  },
  guidance: {
    add: "Add a word", correct: "Correct", addHint: "Say it once and choose how far it reaches.", original: "It was", text: "It should be", textAdd: "What the agent should know", textPlaceholder: "Write it the way you talk", reach: "How far it reaches", why: "Why", whyPlaceholder: "With the reason, it can tell what to do in a similar case",
    whyRequired: "What is kept for long needs a reason", effect: "What happens next", preview: "Change", send: "Tell it", remember: "Remember", saveCorrection: "Save the correction", sent: "It was told", unchanged: "Same as before, nothing changed", similar: "Something close to it is there already", useExisting: "Change that one",
  },
  knowledge: {
    title: "Project knowledge", hint: "What is put here is there for every conversation in the project.", search: "Search sources", add: "Add a source", upload: "Choose files from this computer", note: "Write a note", drop: "Let go to add", empty: "No sources yet", emptyHint: "Drag files here, or add from an address, a repository or a connector.",
    kinds: { file: "File", note: "Note", link: "Web page", repository: "Repository", folder: "Folder", conversation: "Conversation" }, states: { ready: "Ready", queued: "Queued", reading: "Reading", failed: "Could not be read", stale: "The original changed", syncing: "Syncing" }, uses: { always: "Always there", search: "Looked up when needed", off: "Not used" },
    useHints: { always: "The whole text goes into every conversation and takes the most room", search: "Only the passages that matter", off: "Stays in the library, unseen by the agent" }, use: "How it is used", sort: { recent: "Recently updated", name: "Name", size: "Size", used: "Times quoted" }, onlyProblems: (count) => `${count} to look at`,
    children: (count) => `${count} file${s(count)}`, cited: (count) => `Quoted ${count} time${s(count)}`, neverCited: "Never quoted", refresh: "Update", refreshAll: "Update all", remove: "Remove", removeAsk: (count, name) => (count === 1 ? `Remove “${name}”?` : `Remove ${count} sources?`),
    removeNote: "Later conversations no longer use it. Answers already given stay, with their quotes marked as removed.", removed: "Source removed", text: "What was read", textHint: "This is what the agent sees. A file with a difficult layout may lose something, so check it here.", passages: (count) => `${count} passage${s(count)}`, usedIn: "Used in", openSource: "See the original",
    noteTitle: "Title", noteBody: "Text", noteBodyPlaceholder: "Paste or write what the agent should know", noteAdd: "Add to knowledge", noteEdit: "Edit note", back: "Back to sources",
  },
  capacity: { title: "Room for knowledge", used: (used, limit) => `${used} / ${limit} tokens`, free: "Free", fits: "All of it fits into every conversation.", searching: "There is more than fits at once. The agent looks up the passages it needs.", nearly: "Almost full. With more, sources are looked up when needed.", over: "Over the limit. Nothing more can be added for now." },
  probe: {
    title: "Try a lookup", hint: "See which passages the agent would take for this question.", label: "Write a question", run: "Look up", taken: "Would be used", cut: "Scored too low to be used", score: (value) => `Relevance ${value}`, none: "Nothing found", noneHint: "Try other words. If it should be there, check that the source is not set to “Not used”.",
    took: (count, ms) => `${count} passage${s(count)} in ${ms} ms`, always: "Always have it there",
  },
  contextWindow: {
    title: "Context", gauge: (text) => `Context ${text}`, used: (text) => `${text} used`, about: (text) => `about ${text}`, free: "Free", rest: "Everything else", restHint: "The difference between total usage and the sum of the estimates above", unsorted: "Not sorted by the provider",
    unsortedHint: "Difference between the total and the reported parts, including estimation error", deferred: "Loaded when needed", deferredHint: "Takes no room now and is not counted as used", contents: "What the conversation holds",
    contentsHint: "Already counted above. Mixed entries combine a provider count for the result with a local estimate for the input.", uncounted: "Brought along, not counted one by one", uncountedMark: "not counted", more: (count) => `${count} more`, reserved: "Kept for the answer",
    measured: { provider: "Counted by the provider", estimate: "Estimated" }, partial: "Estimated from the conversation record. The program's own instructions and tools are not in it", clipped: "Only the beginning is shown here", split: "Local estimates by category", reported: "Provider estimates by category",
    summed: "The total is the sum of the parts", unread: "No reading yet", noLimit: "Limit unknown", sized: (text) => `Holds ${text}`, normal: "Plenty of room", near: "Almost full", tight: "Almost full. Earlier content will be compacted by itself", full: "Full. It has to be compacted before the agent can go on",
    unknown: "Nobody has said how much is used", compactAt: "Compacted by itself from here", compactsAt: (text) => `Compacted by itself at ${text}`, untilCompact: (text) => `About ${text} until it is compacted`, compact: "Compact conversation", went: (before, after) => `Its contents went from about ${before} to about ${after}`,
    details: "See everything in it", mapTitle: "Where the room goes", mapHint: "Point at a part to see what it is. Open it for what is inside.", asBar: "Bar", asGrid: "Grid", view: "Show as", each: (text) => `Each square is about ${text}`, back: "Back to all", nothingIn: "Nothing of this kind", share: "Share",
  },
  inventory: {
    title: "What it sees now", hint: "In order. To change something, change it where it comes from.", search: "Search the context", states: { in: "Whole", summarized: "Summary only", dropped: "Taken out", queued: "Comes next turn" },
    stateHints: { in: "The full text is there", summarized: "The original is out, the main points stay", dropped: "The agent no longer sees it", queued: "Not there yet" }, filterState: "State", pin: "Pin, so tidying leaves it alone", unpin: "Unpin", pinned: "Pinned", exclude: "Take out of the context", restore: "Put back", open: "Change it at its source",
    why: "Why it is here", showText: "See the text", stale: "The content changed", update: "Take the latest", none: "The context is still empty", selectedTokens: (text) => `${text} in all`,
  },
  budget: { title: "How the room is shared", hint: "What is not set is given out by need.", auto: "Auto", autoFor: (name) => `Share “${name}” automatically`, shareOf: (name) => `Tokens for “${name}”`, needs: (text) => `Needs ${text} now`, short: (text) => `Not enough. ${text} would be cut`, over: (text) => `${text} too much. Lower a few`, left: "Not given out", presets: "Usual ways", reset: "All automatic", save: "Use this", saved: "In use" },
  compaction: {
    title: "Tidy the context", hint: "Earlier content becomes its main points to make room. The originals stay in the conversation.", before: "Now", after: "After", saves: (text) => `Frees ${text}`, nothing: "Nothing to tidy now", fates: { keep: "Keep whole", summarize: "Main points", drop: "Take out" }, fateFor: (name) => `What to do with “${name}”`,
    focus: "What to remember above all", focusPlaceholder: "For example: keep every size and price that was settled. The talk around them can go", start: "Tidy", running: "Tidying", stop: "Stop", review: "Check that nothing is missing", reviewHint: "From now on the agent sees only this. You can change it.", apply: "Use this", redo: "Tidy again", doneTitle: "Tidied",
    doneText: (before, after) => `From ${before} to ${after}`, undo: "Bring the originals back", auto: "Tidy by itself when almost full", autoHint: (percent) => `At ${percent}, between two answers`, threshold: "Start at", mark: { auto: "The context was almost full and was tidied", manual: "The context was tidied", handover: "Tidied when handed over" }, markSummary: "See the main points", keptWhole: "Kept whole",
  },
  handover: {
    title: "Hand over to another agent", hint: "There are two ways, and the new one sees different things.", ways: "How", to: "To whom", gets: "It will see", misses: "It will not see", states: { same: "Same", latest: "Latest", new: "New", lost: "Gone" }, note: "A word for it", notePlaceholder: "How far it is, what comes next, what not to try again",
    noteHint: "Only it sees this. Put what is useful for long into the project.", confirm: "Hand over", weight: (text) => `Starts with about ${text}`, noTarget: "No suitable agent is free",
  },
  flow: { title: "How the context changed", hint: "How much each turn used, and when it was tidied or handed over.", round: (at) => `Turn ${at}`, events: { compacted: "Tidied", handed: "Handed over", cleared: "Cleared", added: "Material added" }, limit: "Limit", empty: "Not started yet" },
  memory: {
    title: "Memory", hint: "What was said once is kept here and used in later conversations.", search: "Search memory", add: "Add one", kinds: { preference: "Preference", fact: "Fact", lesson: "Lesson", rule: "Rule", method: "Method" },
    states: { active: "In use", pending: "Waits for you", questioned: "In doubt", superseded: "Replaced", withdrawn: "Withdrawn", expired: "Expired" }, trust: { stated: "You said it yourself", observed: "Seen in work that was done", inferred: "Worked out" }, group: "Group", byScope: "By scope", byKind: "By kind", byTime: "By time",
    showOld: (count) => `${count} no longer used`, hideOld: "Hide those no longer used", used: (count) => `Used ${count} time${s(count)}`, lastUsed: "Last used", unused: "Never used", expires: "Valid until", correct: "Correct", withdraw: "Withdraw", withdrawAsk: "Withdraw this memory?", withdrawNote: "It is no longer used, but the record and its source stay and it can come back.",
    withdrawWhy: "What is wrong with it", restore: "Use it again", confirm: "It is right, keep using it", pin: "Always bring it", unpin: "Bring it when needed", pinned: "Always there", moveScope: "Change the scope", forget: "Delete for good", forgetAsk: "Delete this memory for good?",
    forgetNote: "The text and its revisions are wiped and cannot come back. To only stop using it, withdraw it.", source: "Source", origin: "Where it comes from", revisions: "Revisions", impact: "Impact", conflict: (count) => `Disagrees with ${count} other${s(count)}`, resolve: "Settle it", empty: "No memories yet",
    emptyHint: "Tell the agent “remember …”, or write one here. What it learns by itself also waits here for you.", withdrawSelected: (count) => `Withdraw ${count}`, reasonOf: "Reason",
  },
  summary: { title: "What it knows about you", hint: "An outline made from all memories, read at the start of every conversation.", updated: "Made", ask: "Say what to change", askPlaceholder: "For example: I have moved to Hangzhou. Stop bringing up the old quote", send: "Change", refresh: "Make it again", refreshing: "Making it", stale: (count) => `${count} new not in it yet`, sources: (count) => `From ${count} memor${count === 1 ? "y" : "ies"}`, empty: "No outline yet", emptyHint: "It is made by itself once there are more memories.", viewEdits: "See single memories" },
  controls: {
    title: "How memory works", enabled: "Use memory", enabledHint: "When off, nothing is read or added. What is there stays.", learn: "Learn by itself", learnHint: "It takes from conversations and finished work what is worth keeping, without being told to remember.", review: "Show me before using it", reviewHint: "What it learned waits until you agree.",
    history: "Look into earlier conversations", historyHint: "When needed it looks through them and says which one something came from.", share: "Shared between models", shareHint: "An agent from another maker that takes over knows this too.", exportIt: "Export", importIt: "Import", reset: "Clear memory", resetAsk: "Clear all memory?",
    resetNote: "All memories, revisions and sources are deleted for good. The project's instructions and knowledge stay.", resetWord: "Clear memory", off: "Memory is off. What is here is not used in new conversations.",
  },
  review: {
    title: "Newly learned", hint: "One at a time. It counts once you agree.", progress: (done, total) => `${done} / ${total}`, accept: "Remember", reject: "No", edit: "Change, then remember", later: "Leave for later", acceptAll: "Remember the rest", because: "Because", similarTo: "Would replace", conflictWith: "Disagrees with", done: "All seen",
    doneHint: (accepted, rejected) => `${accepted} remembered, ${rejected} not.`, empty: "Nothing waits for you", emptyHint: "What it learns shows up here.", undo: "Undo the last one", keys: "A remember　E change　R no　Z undo", noted: { saved: "Remembered", updated: "Memory updated", withdrawn: "Forgotten" }, view: "View",
  },
  transfer: {
    title: "Import memories", hint: "Bring them from another assistant, or paste your own.", askTitle: "First ask the other assistant", ask: "Send it the words below and paste its answer here.", prompt: "Please list everything you remember about me: my preferences, habits, what I am working on, the rules you were told to follow. One per line, in the original words, without summing up or leaving anything out.",
    paste: "Paste here", pastePlaceholder: "One per line. Bullets and numbers are taken off", read: "See what is there", found: (count) => `${count} found`, duplicate: "Already there", confirm: (count) => `Import ${count}`, back: "Back to the text", none: "Nothing that can be imported was found", scope: "Where to put them", done: (count) => `${count} imported`,
  },
  impact: { title: "Work it touched", hint: "This work used what was said before the correction. That does not make the result wrong. Pick what is worth another look.", recheck: "Check again", checking: "Checking", fine: "Fine", wrong: "Has to change", skipped: "No need to look", unknown: "Not looked at", all: "Check all again", none: "No work used the old version", used: "It used", open: "Open" },
  methods: {
    title: "Methods on trial", hint: "A method is tried in some work first and spread when it helps.", stages: { trial: "On trial", adopted: "Adopted", retired: "Retired" }, wins: (count) => `Helped ${count} time${s(count)}`, losses: (count) => `Did not help ${count} time${s(count)}`, evidence: "Evidence", adopt: "Use in the whole project", keepTrying: "Keep trying",
    retire: "Retire", ready: "Ready to spread", notYet: (count) => `${count} more to be able to tell`, weak: "Not much of an effect", empty: "No methods on trial", emptyHint: "When the agent finds a better way, it tries it here first.", against: "Compared with before",
  },
  rules: {
    title: "Rules it made for itself", hint: "You did not set these. The agent worked them out. Loosen or drop those that are too strict.", made: "Made by itself", effects: { blocked: (count) => `Kept it from ${count} thing${s(count)}`, asked: (count) => `Made it ask you ${count} time${s(count)}`, slowed: (count) => `Took ${count} more step${s(count)}` },
    examples: "When it happened", keep: "Sensible, keep it", narrow: "Only in some cases", narrowLabel: "Change to", drop: "Drop it", excessive: "May reach too far", kept: "You agreed to it", empty: "It made no rules for itself", save: "Change it so",
  },
  decisions: {
    title: "What was settled", hint: "Everything settled over the months. The agent reads it before it acts.", search: "Search decisions", add: "Note a decision", states: { standing: "Stands", proposed: "Open", questioned: "In doubt", superseded: "Replaced", withdrawn: "Taken back" }, filter: { standing: "Standing", open: "For you to see", all: "All" },
    topic: "Topic", byTopic: "By topic", byTime: "By time", because: "Reason", options: "Not chosen then", affects: "Affects", replaced: "Replaces", replacedBy: "Now", change: "Change the decision", question: "Question it", withdraw: "Take back", withdrawAsk: "Take this decision back?", withdrawNote: "It stays on record but no longer binds later work.",
    confirm: "Still stands", source: "See the discussion", empty: "Nothing is settled yet", emptyHint: "What is settled in a discussion is noted here by itself. You can also write one.", history: (count) => `Changed ${count} time${s(count)}`, noticeTitle: "This is not what was settled", noticeFollow: "Do it as settled", noticeChange: "Change it now", noticeOnce: "Only this once",
    noticeNow: "Wanted now", noticeThen: "Settled before",
  },
  conflicts: {
    title: "They disagree", hint: "Choose one, or say when each applies.", pick: "This one holds", both: "Both, in different cases", bothHint: "Say when each applies", when: (letter) => `${letter} applies to`, whenPlaceholder: "For example: official notices", write: "Neither, write it again", writeLabel: "What is right", why: "Why so", result: "From now on",
    affected: (count) => `${count} piece${s(count)} of work used different versions`, settle: "Settle it", later: "Later", newer: "Newer", stated: "You said it yourself", used: (count) => `Used ${count} time${s(count)}`, suggest: "Suggested", choose: "What to do",
  },
  repeats: {
    title: "You answered this before", asked: (count) => `Asked ${count} time${s(count)}`, askedBy: "Asked by", last: "Last answer", reuse: "Answer as last time", always: "Always answer so", different: "It is different now", answer: "Answer now", send: "Answer", rememberNew: "Use the new one from now on", differs: "Earlier answers differ", why: "Why it asks again",
    standing: "No need to ask", standingHint: "You answered these. The agent goes ahead.", saved: (count) => `Answered for you ${count} time${s(count)}`, stop: "Ask me again", edit: "Change the answer", none: "None yet", noneHint: "Choose “Always answer so” when you answer a question and it shows up here.", search: "Search questions",
  },
  brief: { title: "Where you left off", away: (text) => `You were away for ${text}`, days: (count) => `${count} day${s(count)}`, hours: (count) => `${count} hour${s(count)}`, minutes: (count) => `${count} minute${s(count)}`, needs: "For you to decide", done: "Done", changed: "Changed", moving: "Under way", next: "Next", nothing: "Nothing new while you were away.", resume: "Go on", seen: "Got it", more: (count) => `${count} more` },
  timeline: { title: "How it came here", hint: "What was settled, what changed, who took over.", kinds: { decision: "Decision", milestone: "Milestone", handover: "Handover", correction: "Correction", learned: "Learned", started: "Started" }, empty: "Nothing to look back on yet", now: "Now", gap: (days) => `Rested for ${days} day${s(days)}`, months: "Months" },
  recall: {
    title: "What was said before", label: "What to find", placeholder: "As much as you remember, for example: the angle settled for the greenhouse vents", kinds: { conversation: "Conversation", memory: "Memory", decision: "Decision", knowledge: "Knowledge", work: "Work" }, none: "Nothing found", noneHint: "Try other or fewer words. The conversation may also have been deleted.",
    found: (count) => `${count} place${s(count)}`, use: "Bring into this conversation", using: "Brought in", open: "Open", start: "Looks through conversations, memory, decisions, knowledge and finished work.", searching: "Looking", scope: "Where to look", here: "This project", everywhere: "All projects",
  },
  research: {
    title: "Research", ask: "What to find out", askPlaceholder: "Say the question, what it is for and what you know already. The clearer it is, the better the search.", depth: "How deep", depths: { quick: "Quick", standard: "Standard", deep: "Deep" }, depthHints: { quick: "A few sources for a rough idea", standard: "Many sources, checked against each other", deep: "As complete as possible, back to the originals" },
    sources: "Where to look", noSource: "Choose at least one source", more: "More limits", since: "Not older than", sinceOptions: { any: "Any time", year: "A year", month: "A month", week: "A week" }, only: "Only these sites", avoid: "Not these sites", sitesPlaceholder: "example.org, separated by commas or spaces", badSite: (text) => `“${text}” does not look like a site`, start: "Start",
  },
  questions: { title: "A few things first", hint: "You need not answer. It then goes by its own understanding.", own: "Write my own", ownPlaceholder: "Write your answer", skip: "Skip and start", go: "Go with this", answered: (done, total) => `${done} / ${total} answered` },
  plan: {
    title: "Plan", hint: "It works in this order. Change, add or reorder as you like.", add: "Add a step", placeholder: "What this step should find out", remove: (name) => `Remove “${name}”`, up: "Move up", down: "Move down", drag: (name, at, total) => `“${name}”, step ${at} of ${total}. Arrows move it`, moved: (name, at) => `“${name}” moved to step ${at}`, start: "Start with this plan",
    empty: "The plan is empty. Write at least one step",
  },
  progress: {
    states: { waiting: "Not started", working: "Running", done: "Done", skipped: "Skipped", failed: "Not finished" }, phases: { planning: "Thinking about how to look", searching: "Searching", reading: "Reading", checking: "Checking", writing: "Writing the report", paused: "Paused", interrupted: "Broken off", done: "Research done", failed: "Not finished" },
    found: (count) => `${count} source${s(count)} found`, read: (count) => `${count} read`, pause: "Pause", resume: "Go on", stop: "Stop", finish: "Write the report now", finishHint: "With what is found so far, without looking further", steer: "Add something or change direction", steerPlaceholder: "For example: look for more cases from here, there are enough from abroad", send: "Tell it",
    queued: "It was told. It reads it before the next step", queries: "Searched for", resumeHint: "What was found is still there. It goes on from where it broke off.", leave: "Do something else meanwhile. You are told when it is done.", steps: "Steps",
  },
  report: {
    contents: "Contents", sources: "Sources", claims: "Check", copy: "Copy all", keep: "Keep in project knowledge", kept: "Kept in knowledge", export: "Export", again: "Look further", made: (minutes) => `Took ${minutes}`, cite: (index, title) => `Source ${index}: ${title}`, cites: (count) => `${count} source${s(count)}`, previous: "Previous source", next: "Next source",
    openSource: "Open the original", inList: "See in the list of sources", empty: "The report is not written yet", writing: "Writing", missing: "This source is gone", noQuote: "No quote was kept. Open the original to check",
  },
  sources: {
    title: "Sources", search: "Search sources", kinds: { web: "Web page", paper: "Paper", file: "File", conversation: "Conversation", data: "Data" }, states: { found: "Not read", reading: "Reading", read: "Read", rejected: "Not used", failed: "Could not be opened" }, trust: { primary: "Original", secondary: "Second hand", weak: "Doubtful" }, cited: (count) => `Quoted ${count} time${s(count)}`,
    filters: { cited: "Quoted", all: "All", rejected: "Not used" }, published: "Published", readAt: "Read", quotes: (count) => `${count} quote${s(count)}`, exclude: "Do not use this source", excludeHint: "Whatever used it is checked again", include: "It may be used", copy: "Copy the reference", empty: "No sources yet",
  },
  claims: {
    title: "Check each statement", hint: "What each statement in the report stands on, and whether the sources agree.", states: { verified: "Several agree", single: "One source only", disputed: "Disputed", unsupported: "Nothing found for it" }, support: "For", oppose: "Against", recheck: "Look again", show: "See in the report", all: "All", summary: (good, total) => `${good} of ${total} statements stand on several sources`,
    empty: "Nothing to check",
  },
};
