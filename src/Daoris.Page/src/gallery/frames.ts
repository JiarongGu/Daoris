// The frames a fixture is drawn in, read by the gallery page and by the capture script (`capture.ts`): light and dark in English and Chinese at a width the
// window's wide layout holds (the bar keeps its parts from 64rem), and one narrow frame at the window's least width (640 pixels) at 125% scaling, where the
// narrow layout has taken over. Headless Edge lays a page out no narrower than 492 pixels and crops the picture, so no frame is narrower.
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

export const homes = ["home", "empty", "sessions", "board", "task-open", "task-split", "task-steer",
  "task-output", "task-timeline", "task-landing", "task-proposal",
  "dependencies", "machine", "usage", "preview", "missing", "meadow-preview", "meadow-incomplete",
  "replay", "approval-replay"];
export const states = [...homes, "navigation", "settings", "settings-conflict", "settings-rejected",
  "settings-accounts", "settings-roles", "account-menu",
  "settings-permissions", "settings-grants", "settings-history",
  "session", "turns", "stream", "queued", "refused", "exit", "stopped",
  "inspect-file", "inspect-changes", "inspect-terminal", "inspect-plan", "inspect-artifacts", "inspect-preview", "inspect-changed",
  "hand-back", "hand-back-allowed", "hand-back-refused", "hand-over",
  "ask", "pending", "receipt", "denied", "reduced", "late", "expired", "limit", "probe", "evidence", "history", "restart", "retry"];

/// One fixture in one frame, beside `gallery.html`.
export const frameAddress = (id: string, frame: Frame): string => `gallery.html?id=${id}&theme=${frame.theme}&lang=${frame.lang}`;
