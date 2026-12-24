import type { ArtifactWords } from "./words.tsx";

const s = (n: number) => (n === 1 ? "" : "s");

/** 英文词表，交给 ArtifactsProvider 的 words。 */
export const englishArtifacts: ArtifactWords = {
  common: {
    actionsOf: (name) => `More actions for ${name}`, back: "Back", cancel: "Cancel", clear: "Clear", close: "Close", copied: "Copied", copy: "Copy", copyFailed: "Could not copy", done: "Done",
    failed: "That did not work. Try again", less: (name) => `Decrease ${name}`, more: (name) => `Increase ${name}`, moreActions: "More", open: "Open", remove: "Delete", rename: "Rename", required: "This is required", retry: "Try again", save: "Save",
  },
  kinds: { document: "Document", code: "Code", page: "Web page", app: "App", image: "Image", diagram: "Diagram", slides: "Slides", sheet: "Sheet", data: "Data", audio: "Audio", video: "Video" },
  elements: {
    h1: "Title", h2: "Heading", h3: "Subheading", h4: "Subheading", p: "Paragraph", a: "Link", button: "Button", img: "Image", svg: "Graphic", canvas: "Canvas", input: "Input", textarea: "Input", select: "Select", ul: "List", ol: "List", li: "List item",
    table: "Table", nav: "Navigation", header: "Header", footer: "Footer", section: "Section", article: "Card", aside: "Sidebar", form: "Form", label: "Label", main: "Main", body: "Page", figure: "Figure", video: "Video", div: "Container", span: "Text", strong: "Emphasis", small: "Small text",
  },
  card: { blocked: "No preview right now", failed: "Could not be made", generating: "Writing", outdated: "newer version available", progressOf: (name) => `Progress of ${name}`, resume: "Continue", retry: "Regenerate", stop: "Stop", stopped: "Stopped partway" },
  stage: {
    blocked: "Cannot be shown here", blockedText: "The current settings do not allow previews of this kind.", clearProblems: "Clear these errors", copyDetail: "Copy error", detail: "Full error", empty: "Nothing here yet", emptyText: "It will appear here once written.",
    failed: "Could not be made", failedText: "Something went wrong while generating. Earlier versions are still there.", fallback: "Back to the last working version", line: (n) => `line ${n}`, loading: "Loading", noCall: "This preview does not offer that", strayed: "This page tried to go to another address. It was stopped.", strayedBack: "Back to the page", partial: "Stopped partway", repair: "Ask for a fix", repairAll: "Fix them all",
    repairNote: "Add a note (optional)", resume: "Continue", retry: "Regenerate", runtime: (n) => `${n} error${s(n)} while running`, stopped: "Stopped partway", stoppedText: "Continue from here, or start over.",
  },
  version: {
    all: (n) => `All ${n} versions`, changes: (added, removed) => `${added} line${s(added)} added, ${removed} removed`, compareLatest: "Compare with latest", comparePrevious: "Compare with previous", duplicate: "Save as a new artifact", earlier: "Earlier versions",
    latest: "Latest", name: "Name this version", next: "Next version", none: "No versions yet", noneText: "Every change adds one here.", nowOf: (n, all) => `Version ${n} of ${all}`, number: (n) => `Version ${n}`, previous: "Previous version", published: "Shared",
    rename: "Rename", restore: "Restore this version", restoreHint: "Adds a new version. The current one stays in history", restoredFrom: (n) => `Restored from version ${n}`, title: "Version history", toLatest: "Go to latest", viewingOld: (n, latest) => `Viewing version ${n}. The latest is version ${latest}`,
  },
  compare: { changes: "Changes", close: "Stop comparing", divider: "Divider between versions", from: "Older version", layout: "Layout", same: "Pick two different versions to compare.", side: "Side by side", swap: "Swap", swipe: "Overlay", title: "Compare versions", to: "Newer version" },
  source: {
    clearLines: "Clear selection", copyFile: "Copy all", copyLines: "Copy lines", discard: "Discard", edit: "Edit", empty: "No source", emptyText: "This artifact has no source files to show.", files: "Files", line: (n) => `Line ${n}`,
    lines: (from, to) => (from === to ? `Line ${from} selected` : `Lines ${from}–${to} selected`), save: "Save as new version", tabHint: "Press Esc, then Tab, to leave the editor", unsaved: "Unsaved changes", view: "Back to viewing", wrap: "Wrap lines",
  },
  workbench: {
    close: "Close", closeSide: "Close panel", closeTab: (name) => `Close ${name}`, copy: "Copy content", copyMore: "Copy and export", expand: "Expand", label: (name) => `Artifact: ${name}`, open: "Open artifacts", others: "Switch artifact", refresh: "Reload",
    resizeSide: "Resize panel", share: "Share", shared: "Shared", shrink: "Shrink", views: "View",
  },
  ask: {
    annotate: "Comment", edit: "Ask for a change", more: "More changes", pick: "Pick something to change", pickingStop: "Stop picking", placeholder: "How should it change?", queue: "Add to queue", quote: "Quote in chat", region: "Select an area", regionHint: "Drag to select an area. Esc to cancel",
    removeTarget: (name) => `Remove ${name}`, send: "Send", stop: "Stop", targets: (n) => `${n} selected`, title: "Ask for a change to the selection", toolbar: "Selection actions", whole: "Describe what to change",
  },
  revision: { cancel: "Cancel", cancelled: "Cancelled", done: "Changed", failed: "Not changed", none: "No changes asked for yet. Select something, or write below.", open: "See this version", queued: "Queued", retry: "Try again", stop: "Stop", undo: "Undo", working: "Changing" },
  note: {
    add: "Write a comment", allDone: "All done.", include: (n) => `Include comment ${n}`, lost: "What this pointed at is gone", none: "No comments yet", noneText: "Pick a spot on the page and write what you think.", open: "Open", pin: (n, text) => `Comment ${n}: ${text}`,
    placeholder: (name) => `Say something about “${name}”`, remove: "Delete comment", reopen: "Reopen", replies: (n) => `${n} repl${n === 1 ? "y" : "ies"}`, reply: "Reply", replySubmit: "Reply", resolve: "Resolve", resolved: "Resolved", sendAll: (n) => `Send ${n} to the assistant`,
    sendOne: "Ask the assistant to change it", sent: "Sent to the assistant", submit: "Add", thread: "Comment thread", title: "Comments",
  },
  tweak: { askMore: "Suggest more controls", changed: (n) => `${n} change${s(n)}`, ownColor: "Custom colour", reset: "Reset", resetOne: (name) => `Reset ${name}`, save: "Save as new version" },
  share: {
    title: (name) => `Share “${name}”`, who: "Who can see it", how: "How to share", link: "Link", embed: "Embed", copyLink: "Copy link", open: "Open link", people: "Invited people", since: "Shared since",
    audience: { private: "Only me", people: "Invited people", team: "My team", link: "Anyone with the link", public: "Everyone" },
    about: { private: "Not shared. Nobody else can open it", people: "Only people you invite can open it", team: "Everyone on your team can open it", link: "Anyone who has the link can view it. It is not listed in search", public: "Anyone can find and open it" },
    update: (n) => `Update to version ${n}`, behind: (shared, latest) => `Others see version ${shared}. Yours is at version ${latest}.`, follow: "Always show the latest version", followLatest: "Your changes show up for others", followFixed: (n) => `Others keep seeing version ${n}`,
    remix: "Let others make their own copy", remixAbout: "They get a copy. Yours stays as it is", canView: "Can view", canComment: "Can comment", canEdit: "Can edit", invite: "Invite", invitee: "Name or email", role: "Access", roleOf: (name) => `Access for ${name}`, removePerson: (name) => `Stop sharing with ${name}`,
    noPeople: "Nobody invited yet.", pending: "Invited", domains: "Sites allowed to embed it", domainsAbout: "Only these sites can embed it.", noDomains: "No sites are allowed yet, so embeds stay blank.", addDomain: "Add site", removeDomain: (name) => `Remove ${name}`, wrongDomain: "That does not look like a site address, such as example.com.",
  },
  published: { home: "Home", remix: "Make it mine", remixHint: "Copies it to you. The original stays as it is", report: "Report", unverified: "Someone else made this and it has not been verified. Do not enter passwords or payment details." },
  export: { title: "Export", format: "Format", name: "File name", place: "Save to", start: "Export", running: "Exporting", cancel: "Cancel export", retry: "Try again", done: "Exported", again: "Export another", more: "More options" },
  saveAs: {
    title: "Save as", place: "Location", conflict: "What to do about the existing file", exists: (name) => `“${name}” is already here.`, keepBoth: "Keep both", keepBothAbout: "The new one gets a number", replace: "Replace it", replaceAbout: "The existing file is overwritten",
    cleaned: (name) => `Will be saved as “${name}”. Some characters cannot be used in file names.`,
  },
  app: {
    gate: (name) => `“${name}” would like to use`, required: "Required", remember: "Remember this choice", lacking: "It cannot open without what is required.", later: "Not now", open: "Allow and open", nothing: "No permissions needed", nothingText: "This app only uses its own content.",
    willAsk: "Will ask when needed", denied: "Not allowed", allowed: "Allowed", used: "Last used", reset: "Ask for everything again", usedOf: (used, all) => `${used} of ${all} used`, space: "Storage", whose: "Whose data", mine: "Only me", shared: "Shared",
    noData: "Nothing stored.", deleteEntry: (name) => `Delete ${name}`, exportData: "Export data", clear: "Clear", clearMine: "Clear mine", clearShared: "Clears it for everyone. Confirm",
  },
  live: { title: "Data sources", fresh: "Up to date", refreshing: "Fetching", stale: "Out of date", failed: "Could not fetch. Showing the last data", paused: "Not updating", every: "Update every", refresh: "Update now" },
  leave: { title: "Leave this page?", text: "A link in the artifact wants to open a web page outside.", stay: "Stay", go: "Open", trust: (host) => `Do not ask again for ${host}` },
  library: {
    title: "Artifacts", search: "Search artifacts", sort: "Sort", recent: "Recently changed", name: "Name", kind: "Kind", layout: "Layout", grid: "Grid", list: "List", create: "New", filter: "Filter", all: "All", pinned: "Starred", shared: "Shared", pin: "Star", unpin: "Unstar",
    failed: "Could not load artifacts", loading: "Loading artifacts", empty: "No artifacts yet", emptyText: "Ask the assistant for a document, page or small app and it will appear here.", noMatch: "No matching artifacts", clearFilters: "Clear filters", more: "More", choose: (name) => `Select ${name}`,
    chosen: (n) => `${n} selected`, chooseAll: "Select all", clearChosen: "Clear selection",
  },
  template: {
    title: "Templates", search: "Search templates", category: "Category", own: "Ours", blank: "Start blank", failed: "Could not load templates", noMatch: "No matching templates", noMatchText: "Try other words, or just say what you want.", use: "Use template", start: "Start", discuss: "Talk it over first", by: "By", needs: "Uses",
    startTitle: "What would you like to make?", startPlaceholder: "Describe what you want", form: "Make it a",
  },
  slides: {
    all: "All slides", layout: "View", page: "Single", overview: "Overview", notes: "Notes", notesPlaceholder: "What to say on this slide", noNotes: "No notes for this slide.", resizeNotes: "Resize notes", previous: "Previous slide", next: "Next slide", present: "Present", presentHow: "How to present", presenter: "Presenter view",
    presenterAbout: "Notes, next slide and time", fromStart: "From the beginning", add: "Add slide", addAfter: "Add slide after", duplicate: "Duplicate", hide: "Skip when presenting", unhide: "Show when presenting", up: "Move earlier", down: "Move later", lastOne: "At least one slide has to stay", ask: "Ask to change this slide", empty: "No slides yet",
    failed: "This slide could not be made", making: (n) => `Making slide ${n}`, jump: (n, all) => `Go to slide. Now ${n} of ${all}`, pageOf: (n, title, hidden) => `Slide ${n}, ${title}${hidden ? ", skipped when presenting" : ""}`,
    showing: (name) => `Presenting: ${name}`, ended: "End of slides. Press again to leave.", black: "Screen is black", blackout: "Black screen", stop: "Stop presenting", nextUp: "Next", lastPage: "This is the last slide", pauseClock: "Pause timer", resumeClock: "Resume timer", resetClock: "Restart timer",
  },
  browser: {
    title: "Browser", tabs: "Tabs", newTab: "New tab", closeTab: (name) => `Close ${name}`, untitled: "Untitled", controlled: "in use by the assistant", waiting: "Waiting for you", back: "Back", forward: "Forward", reload: "Reload", stop: "Stop loading", home: "Home", address: "Address", placeholder: "Enter an address",
    copyAddress: "Copy address", openExternal: "Open in your browser", suggestions: "Suggestions", loading: "Loading page", security: { local: "On this computer", secure: "Encrypted connection", insecure: "Connection is not encrypted", blocked: "Blocked by policy" },
    viewport: "Viewport", device: "Device", devices: { phone: "Phone", tablet: "Tablet", laptop: "Laptop", desktop: "Desktop" }, custom: "Custom", fill: "Fill", width: "Width", height: "Height", rotate: "Rotate", zoom: "Zoom", zoomFit: "Fit", panels: "Developer panels", closePanel: "Close panel",
  },
  inspect: {
    console: "Console", level: "Level", all: "All", warnings: "Warnings and up", errors: "Errors only", filter: "Filter", sendErrors: "Send to assistant", copyAll: "Copy all", clear: "Clear", noConsole: "The console is empty.", noMatch: "No matches.", network: "Network", onlyFailed: "Failed only", noNetwork: "No requests yet.",
    address: "Address", status: "Status", kind: "Type", size: "Size", time: "Time", pending: "Pending", element: "Selected element", path: "Ancestors", reveal: "Show on page", source: "View source", copyLocator: "Copy selector", noShots: "No screenshots yet.", attach: "Attach to chat",
    styles: { color: "Text", "background-color": "Background", "font-size": "Font size", "font-weight": "Weight", "line-height": "Line height", padding: "Padding", margin: "Margin", "border-radius": "Radius", display: "Display", gap: "Gap" },
  },
  server: { none: "No preview servers configured.", stopped: "Stopped", starting: "Starting", running: "Running", failed: "Failed to start", unhealthy: "Not responding", start: "Start", stop: "Stop", restart: "Restart", logs: "View logs", configure: "Preview server settings" },
  agent: {
    assistant: "Assistant", states: { working: (name) => `${name} is working`, waiting: (name) => `${name} is waiting for you`, handed: () => "You are in control", done: (name) => `${name} is done` }, takeOver: "Take over", handBack: "Hand back", stop: "Stop",
    activity: "What the assistant did", noActions: "No actions yet", waiting: "Waiting for you", denied: "You did not allow this", openShot: "View the screen at that moment",
    kinds: { open: "Open", click: "Click", type: "Type", select: "Select", scroll: "Scroll", read: "Read", shot: "Screenshot", wait: "Wait", submit: "Submit", upload: "Upload", download: "Download", script: "Run script", tab: "Switch tab" },
  },
  site: {
    asks: (host, title) => `Needs your approval on ${host}: ${title}`, sends: "What will be sent", files: "Files to upload", why: "Why not? (optional)", deny: "Do not allow", myself: "I will do it", howLong: "For how long", left: (time) => `${time} left`, show: (name) => `Show ${name}`, hide: (name) => `Hide ${name}`,
    allow: { purchase: "Confirm payment", delete: "Confirm deletion", other: "Allow" }, checked: { purchase: "I checked the amount and items. A payment may not be refundable", delete: "I know this cannot be recovered", other: "I checked this. It cannot be undone" },
    allowance: { once: () => "Just this once", session: () => "For this conversation", always: (host) => `Always on ${host}` }, settled: { allowed: "Allowed", denied: "Not allowed", expired: "Expired", superseded: "No longer needed" },
    kinds: { open: "Open site", read: "Read content", click: "Click", type: "Fill in", submit: "Submit", upload: "Upload", download: "Download", login: "Sign in", purchase: "Payment", delete: "Delete", publish: "Publish", script: "Run script" },
    planAbout: "Once approved, steps within the plan are not asked about one by one. Payments and deletions still are.", planSites: "Sites it will use", planAvoids: "It will not", planApprove: "Go ahead", planEdit: "Change the plan",
    rules: { ask: "Always ask", allow: "Allow", block: "Never" }, ruleOf: (host) => `Rule for ${host}`, addSite: "Add site", removeRule: (host) => `Remove ${host}`, noRules: "No sites have their own rule. You will be asked first.", locked: "Set by an administrator",
  },
};
