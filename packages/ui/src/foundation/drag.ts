import "./drag.css";

export interface DragPoint { x: number; y: number; dx: number; dy: number; /** Held to carry a copy. */ altKey: boolean }
export interface DragOptions {
  /** How far the pointer goes before a press becomes a drag. */
  threshold?: number;
  cursor?: "col" | "row" | "grab" | "move";
  /** `hold` waits for a finger to rest first, so that a finger that moves at once scrolls the page. For a handle made for dragging, `now`. */
  touch?: "now" | "hold";
  onStart?: (at: DragPoint) => void;
  onMove: (at: DragPoint) => void;
  /** `kept` is false when Escape, a lost pointer or a window that went away called it off. */
  onEnd: (kept: boolean, at: DragPoint) => void;
  /** Let go before it became a drag. */
  onPress?: (at: DragPoint) => void;
}

/** How long a finger rests before it lifts what is under it. */
const rest = 260;

/** One press followed until it ends. Moves are answered once a frame, Escape calls it off, and the click a drag ends in is swallowed. Returns the way to call it off from outside. */
export function beginDrag(event: Pick<PointerEvent, "altKey" | "button" | "isPrimary" | "clientX" | "clientY" | "pointerId" | "pointerType">, { threshold = 4, cursor = "grab", touch = "now", onStart, onMove, onEnd, onPress }: DragOptions): () => void {
  if (event.button !== 0 || !event.isPrimary) return () => undefined;
  const { clientX, clientY, pointerId } = event, root = document.documentElement, waits = touch === "hold" && event.pointerType === "touch";
  let started = false, over = false, frame = 0, at: DragPoint = { x: clientX, y: clientY, dx: 0, dy: 0, altKey: event.altKey };
  const start = () => {
    started = true;
    root.dataset.duDrag = cursor;
    onStart?.(at);
  };
  const hold = waits ? setTimeout(start, rest) : undefined;
  const move = (next: PointerEvent) => {
    if (next.pointerId !== pointerId) return;
    at = { x: next.clientX, y: next.clientY, dx: next.clientX - clientX, dy: next.clientY - clientY, altKey: next.altKey };
    if (!started) {
      const far = Math.hypot(at.dx, at.dy);
      if (waits) { if (far > 8) end(false); return; }
      if (far < threshold) return;
      start();
    }
    frame ||= requestAnimationFrame(() => { frame = 0; onMove(at); });
  };
  const end = (kept: boolean) => {
    if (over) return;
    over = true;
    clearTimeout(hold);
    cancelAnimationFrame(frame);
    window.removeEventListener("pointermove", move);
    window.removeEventListener("pointerup", up);
    window.removeEventListener("pointercancel", lost);
    window.removeEventListener("keydown", key, true);
    window.removeEventListener("blur", away);
    window.removeEventListener("touchmove", still);
    window.removeEventListener("contextmenu", quiet, true);
    if (!started) { if (kept) onPress?.(at); return; }
    delete root.dataset.duDrag;
    if (kept) onMove(at);
    onEnd(kept, at);
    const swallow = (click: Event) => { click.stopPropagation(); click.preventDefault(); };
    window.addEventListener("click", swallow, { capture: true, once: true });
    setTimeout(() => window.removeEventListener("click", swallow, true), 0);
  };
  const up = (next: PointerEvent) => { if (next.pointerId === pointerId) end(true); };
  const lost = (next: PointerEvent) => { if (next.pointerId === pointerId) end(false); };
  const away = () => end(false);
  const key = (next: KeyboardEvent) => {
    if (next.key !== "Escape" || !started) return;
    next.preventDefault();
    next.stopPropagation();
    end(false);
  };
  // A finger that carries something does not scroll the page, and a long press does not open the page's menu.
  const still = (next: TouchEvent) => { if (started && next.cancelable) next.preventDefault(); };
  const quiet = (next: Event) => { if (waits) next.preventDefault(); };
  window.addEventListener("pointermove", move);
  window.addEventListener("pointerup", up);
  window.addEventListener("pointercancel", lost);
  window.addEventListener("keydown", key, true);
  window.addEventListener("blur", away);
  window.addEventListener("touchmove", still, { passive: false });
  window.addEventListener("contextmenu", quiet, true);
  if (!threshold && !waits) start();
  return away;
}

/** Scrolls a box while a drag rests near its edge, faster the nearer it is. `after` hears of each step, since what is under the pointer changed. */
export function edgeScroll(box: HTMLElement, after: () => void, axis: "x" | "y" = "y") {
  let frame = 0, speed = 0;
  const step = () => {
    frame = 0;
    if (!speed) return;
    const before = axis === "y" ? box.scrollTop : box.scrollLeft;
    if (axis === "y") box.scrollTop += speed; else box.scrollLeft += speed;
    if ((axis === "y" ? box.scrollTop : box.scrollLeft) !== before) after();
    frame = requestAnimationFrame(step);
  };
  return {
    move(x: number, y: number) {
      const edge = box.getBoundingClientRect(), zone = 32;
      const at = axis === "y" ? y : x, low = axis === "y" ? edge.top : edge.left, high = axis === "y" ? edge.bottom : edge.right;
      const inside = axis === "y" ? x > edge.left - 40 && x < edge.right + 40 : y > edge.top - 20 && y < edge.bottom + 20;
      speed = !inside ? 0 : at < low + zone ? -Math.min((low + zone - at) / 3, 14) : at > high - zone ? Math.min((at - high + zone) / 3, 14) : 0;
      if (speed && !frame) frame = requestAnimationFrame(step);
    },
    stop() { cancelAnimationFrame(frame); frame = 0; speed = 0; },
  };
}
