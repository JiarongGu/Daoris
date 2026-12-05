/// What an act just made is shown to the owner, by one rule for every act that makes a row: its answer names the row (`made`), and the page opens it, brings it into view,
/// marks it for a moment and gives it the focus. The row may be drawn after the answer, so the page looks again at each change of the page and gives up at a deadline.
/// The palette's account hit uses the same to arrive at the account it found.
import type { PressReply } from "../gen/contract.ts";
import { go } from "./router.ts";

/// What is done to the row once it is drawn, in this order.
export type Target = { open(): void; scroll(): void; mark(): void; focus(): void };

/// The page as this rule sees it: the row by id, a look at each change of what is drawn, and a deadline. Each of the last two gives the way to let it go.
export type Scene = { find(id: string): Target | null; watch(look: () => void): () => void; later(give: () => void, ms: number): () => void; go(place: string): void };

/// How the row is held in the middle: `centre` brings it there, `watch` looks at each change of the page, `owner` hears the owner's first wheel, touch or key,
/// and `later` ends the hold at its time. Each of the last three gives the way to let it go.
export type Settle = { centre(): void; watch(look: () => void): () => void; owner(act: () => void): () => void; later(stop: () => void, ms: number): () => void };

const deadline = 5000;
const marked = 2600;
let release: (() => void) | undefined;

function give(target: Target): void {
  target.open();
  target.scroll();
  target.mark();
  target.focus();
}

let letGo: (() => void) | undefined;

/// Holds the row in the middle while the list settles around it (a sign-in that ends moves its account up the order): at each change it is brought back, until the
/// owner's own hand takes the pane (never pulled back against it), the time is up, or a row shown later takes the hold.
export function hold(settle: Settle): void {
  letGo?.();
  const stops: (() => void)[] = [];
  const stop = () => {
    for (const s of stops.splice(0)) s();
    if (letGo === stop) letGo = undefined;
  };
  letGo = stop;
  settle.centre();
  stops.push(settle.watch(() => { settle.centre(); }), settle.owner(stop), settle.later(stop, marked));
}

/// Shows the row `id` when it is drawn: at once where it already is, else when it arrives, and never if it has not by the deadline. A later one replaces an earlier that waits.
export function reveal(id: string, scene: Scene = page): void {
  release?.();
  release = undefined;
  const there = scene.find(id);
  if (there) { give(there); return; }
  const stops: (() => void)[] = [];
  const stop = () => { for (const s of stops.splice(0)) s(); if (release === stop) release = undefined; };
  stops.push(scene.watch(() => { const found = scene.find(id); if (found) { stop(); give(found); } }));
  stops.push(scene.later(stop, deadline));
  release = stop;
}

/// The one rule: an answer that names the row it made shows it; one that names a session (a place, `session/` and its id, no row) opens it.
export function revealMade(reply: Pick<PressReply, "made">, scene: Scene = page): void {
  if (reply.made?.startsWith("session/")) scene.go(reply.made);
  else if (reply.made) reveal(reply.made, scene);
}

const page: Scene = {
  go,
  find(id) {
    const el = document.querySelector<HTMLElement>(`[data-row="${CSS.escape(id)}"]`);
    if (!el) return null;
    return {
      open: () => {
        for (let up: Element | null = el; up; up = up.parentElement) if (up instanceof HTMLDetailsElement) up.open = true;
        const own = el.querySelector<HTMLDetailsElement>(":scope > details");
        if (own) own.open = true;
      },
      scroll: () => {
        // The row is brought to the middle of the pane that scrolls it and held there (see `hold`).
        const pane = (() => { for (let up = el.parentElement; up; up = up.parentElement) if (/(auto|scroll)/.test(getComputedStyle(up).overflowY)) return up; return null; })();
        hold({
          centre: () => {
            if (!pane) { el.scrollIntoView({ block: "center" }); return; }
            const [row, box] = [el.getBoundingClientRect(), pane.getBoundingClientRect()];
            pane.scrollTop += row.top - box.top - (box.height - row.height) / 2;
          },
          watch: page.watch,
          owner: (act) => {
            const events = ["wheel", "touchstart", "keydown"] as const;
            for (const name of events) window.addEventListener(name, act, { passive: true, capture: true });
            return () => { for (const name of events) window.removeEventListener(name, act, { capture: true }); };
          },
          later: page.later,
        });
      },
      mark: () => { el.classList.add("made"); setTimeout(() => el.classList.remove("made"), marked); },
      focus: () => {
        const summary = el.querySelector<HTMLElement>(":scope > details > summary");   // a line that opens in place is focused where it is pressed
        if (!summary && !el.hasAttribute("tabindex")) el.tabIndex = -1;
        (summary ?? el).focus({ preventScroll: true });
      },
    };
  },
  watch(look) {
    const seen = new MutationObserver(look);
    seen.observe(document.body, { childList: true, subtree: true });
    return () => seen.disconnect();
  },
  later(stop, ms) {
    const timer = setTimeout(stop, ms);
    return () => clearTimeout(timer);
  },
};
