/// What an act just made is shown to the owner, by one rule for every act that makes a row: its answer names the row (`made`), and the page opens it, brings it into view,
/// marks it for a moment and gives it the focus. The row may be drawn after the answer, so the page looks again at each change of the page and gives up at a deadline.
/// The palette's account hit uses the same to arrive at the account it found.
import type { PressReply } from "../gen/contract.ts";

/// What is done to the row once it is drawn, in this order.
export type Target = { open(): void; scroll(): void; mark(): void; focus(): void };

/// The page as this rule sees it: the row by id, a look at each change of what is drawn, and a deadline. Each of the last two gives the way to let it go.
export type Scene = { find(id: string): Target | null; watch(look: () => void): () => void; later(give: () => void, ms: number): () => void };

const deadline = 5000;
const marked = 2600;
let release: (() => void) | undefined;

function give(target: Target): void {
  target.open();
  target.scroll();
  target.mark();
  target.focus();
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

/// The one rule: an answer that names the row it made shows it.
export function revealMade(reply: Pick<PressReply, "made">, scene: Scene = page): void {
  if (reply.made) reveal(reply.made, scene);
}

const page: Scene = {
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
        // The row is brought to the middle of the pane that scrolls it, and held there while the list settles around it (a sign-in that ends moves its account up the order).
        const pane = (() => { for (let up = el.parentElement; up; up = up.parentElement) if (/(auto|scroll)/.test(getComputedStyle(up).overflowY)) return up; return null; })();
        const centre = () => {
          if (!pane) { el.scrollIntoView({ block: "center" }); return; }
          const [row, box] = [el.getBoundingClientRect(), pane.getBoundingClientRect()];
          pane.scrollTop += row.top - box.top - (box.height - row.height) / 2;
        };
        centre();
        const settling = new MutationObserver(centre);
        settling.observe(document.body, { childList: true, subtree: true });
        setTimeout(() => settling.disconnect(), marked);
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
