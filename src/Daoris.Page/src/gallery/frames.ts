// The frames a fixture is drawn in, read by the gallery page and by the capture script (`capture.ts`): light and dark in English and Chinese at a width the
// window's wide layout holds (the bar keeps its parts from 64rem), and one narrow frame at the window's least width (640 pixels) at 125% scaling, where the
// narrow layout has taken over. Headless Edge lays a page out no narrower than 492 pixels and crops the picture, so no frame is narrower.
/// A model changed where the conversation stands (`switching.ts`).
export const switches = ["switch", "switch-models", "switch-tuning", "switch-tuned", "switch-waiting", "switch-refused", "switch-program", "switch-unread"], switched = "session/75";

/// Coming back to work that was left (`returning.ts`).
export const returning = ["return-line", "return-taken", "return-unsent"];

/// Somebody new where work was left (`welcoming.ts`): beside the first talk, giving one task away, their own question for it, on their card, and the roles to choose from.
export const welcoming = ["welcome", "welcome-give", "welcome-ask", "welcome-card", "welcome-ways"];

export type Frame = { name: string; theme: "light" | "dark"; lang: "en" | "zh-Hans"; width: number };

export const frames: Frame[] = [
  { name: "light-en", theme: "light", lang: "en", width: 1024 },
  { name: "dark-en", theme: "dark", lang: "en", width: 1024 },
  { name: "light-zh", theme: "light", lang: "zh-Hans", width: 1024 },
  { name: "dark-zh", theme: "dark", lang: "zh-Hans", width: 1024 },
  { name: "narrow", theme: "light", lang: "en", width: 512 },
];

/// How tall a frame is, in the gallery and in a capture.
export const height = 720;

/// One piece of work from the person's first words to its result, each step a state of its own (`market.ts`).
export const chapters = ["market-start", "market-work", "market-question", "market-writing", "market-handover", "market-review", "market-changed", "market-result"];
/// Whom a new conversation is with (`parlour.ts`).
export const starts = ["start", "start-one", "start-checked", "start-several", "start-list", "start-roles", "start-options", "start-along"];
export const homes = [...starts, "empty", "sign-in", "home", "results", "sessions", "task-open",
  "dependencies", "machine", "usage", "preview", "missing", "meadow-preview", "meadow-incomplete",
  "replay", "approval-replay"];
/// The task that each of these shows on its own page.
export const requests: Record<string, string> = {
  "task": "task/2", "task-ask": "task/6", "task-decide": "task/8", "task-result": "task/7", "task-part": "task/3",
  "task-split": "task/10", "task-steer": "task/10", "task-checks": "task/4", "task-timeline": "task/1", "task-landing": "task/9",
};
/// The shared components by themselves, in the states a place seldom shows all at once.
export const kits = ["kit-controls", "kit-fields", "kit-floating", "kit-lists", "kit-states", "kit-charts", "kit-models"];
export const states = [...chapters, ...kits, ...homes, ...Object.keys(requests), "conversation", "handed-out", "asked", "asked-there", "companion", "along", "keep", "relay", "relay-waiting", ...switches, ...returning, ...welcoming, "circle", "circle-absent", "learned", "regulars", "direction", "direction-accounts", "direction-unreported",
  "navigation", "search", "settings", "settings-back", "settings-empty", "settings-conflict", "settings-rejected",
  "settings-accounts", "settings-account", "settings-sign-in", "settings-companions", "settings-companion", "settings-posts", "settings-roles", "settings-role", "settings-handing", "settings-models", "settings-project", "settings-all", "account-menu",
  "settings-permissions", "settings-grants", "settings-history", "settings-extensions",
  "session", "context", "reading", "find", "turns", "stream", "queued", "refused", "exit", "stopped",
  "inspect-file", "inspect-changes", "inspect-terminal", "inspect-plan", "inspect-artifacts", "inspect-materials", "inspect-preview", "inspect-changed",
  "hand-back", "hand-back-allowed", "hand-back-refused", "hand-over",
  "ask", "pending", "receipt", "denied", "reduced", "late", "expired", "limit", "probe", "evidence", "history", "restart", "retry"];

/// The place a fixture opens at.
export const placeOf = (id: string): string => requests[id] ??
  (id.startsWith("settings") ? "settings" : homes.includes(id) ? "home" : id === "conversation" ? "session/21" : id === "handed-out" ? "session/40" : id === "asked" ? "session/90" : id === "asked-there" ? "session/91" : ["companion", "along", "keep", "relay", "relay-waiting"].includes(id) ? "session/70" : switches.includes(id) ? switched : returning.includes(id) ? id === "return-taken" ? "session/61" : "session/60" : welcoming.includes(id) ? id === "welcome-card" ? "settings" : id === "welcome-give" ? "task/21" : "session/81" : id === "circle" || id === "circle-absent" || id === "learned" || id === "regulars" ? "session/60" : "session/7");

/// One fixture in one frame, beside `gallery.html`.
export const frameAddress = (id: string, frame: Pick<Frame, "theme" | "lang">): string => `gallery.html?id=${id}&theme=${frame.theme}&lang=${frame.lang}`;
