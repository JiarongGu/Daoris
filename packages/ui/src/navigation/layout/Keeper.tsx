import { useLayoutEffect, useRef } from "react";

/**
 * A piece of the page that can be carried to another place without being made again. A conversation dragged to the other half of the window keeps
 * its scroll, its half-written message and its focus. React draws into `host`; an `Outlet` says where `host` stands now.
 */
export class Keeper {
  readonly host: HTMLDivElement;
  private readonly scrolled = new Map<Element, { top: number; left: number }>();
  private focus: HTMLElement | null = null;

  constructor(className: string) {
    this.host = document.createElement("div");
    this.host.className = className;
    this.host.addEventListener("scroll", ({ target }) => {
      if (target instanceof Element) this.scrolled.set(target, { top: target.scrollTop, left: target.scrollLeft });
    }, { capture: true, passive: true });
  }

  move(into: Element) {
    const { host } = this;
    if (host.parentElement === into) return;
    const held = document.activeElement;
    if (held instanceof HTMLElement && host.contains(held)) this.focus = held;
    const before = [...this.scrolled].filter(([node]) => host.contains(node));
    const carry = into as Element & { moveBefore?: (node: Node, before: Node | null) => void };
    // `moveBefore` keeps frames and motions alive as well. It refuses a piece that is not on the page yet.
    try { if (host.isConnected && carry.moveBefore) carry.moveBefore(host, null); else into.append(host); } catch { into.append(host); }
    this.scrolled.clear();
    if (into === lot) { for (const [node, at] of before) this.scrolled.set(node, at); return; }
    for (const [node, at] of before) { node.scrollTop = at.top; node.scrollLeft = at.left; this.scrolled.set(node, at); }
    if (this.focus?.isConnected && document.activeElement !== this.focus && (document.activeElement === document.body || !document.activeElement)) this.focus.focus({ preventScroll: true });
    this.focus = null;
  }

  /** Set aside between two places. It stays on the page, unseen, so nothing in it starts again. */
  park() {
    if (!lot) { lot = document.createElement("div"); lot.hidden = true; lot.dataset.duKeep = ""; }
    if (!lot.isConnected) document.body.append(lot);
    this.move(lot);
  }

  drop() { this.host.remove(); this.scrolled.clear(); }
}
let lot: HTMLDivElement | null = null;

export function Outlet({ keeper, className }: { keeper: Keeper | undefined; className?: string }) {
  const node = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const own = node.current!;
    if (!keeper) return;
    keeper.move(own);
    // Its next place may already have taken it.
    return () => { if (keeper.host.parentElement === own) keeper.park(); };
  }, [keeper]);
  return <div ref={node} className={className} />;
}
