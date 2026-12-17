import { useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";
import type { Row } from "../gen/views.ts";
import { readPosition } from "./navigation.ts";
import type { Store } from "./store.ts";

/// Follow-the-foot scrolling for a transcript: while the reader is at the foot the scroll area follows what grows inside it (a new row, a run card changing a
/// line), and once they scroll up it holds its place and says so (`behind`), with `toFoot` to return. `ref` goes on the scroll area, `content` on what grows in it.
export function useFollow(store: Store, session: Row) {
  const reading = store.reading(session.id);
  const area = useRef<HTMLElement | null>(null);
  const [grows, setGrows] = useState<HTMLElement | null>(null);
  const atFoot = useRef(true);
  const [behind, setBehind] = useState(false);
  const anchor = useRef<{ first: HTMLElement; top: number } | null>(null);

  // Keep a row and its offset, so a taller entry above it on the next visit
  // doesn't move the line the reader left on screen.
  useLayoutEffect(() => {
    const el = area.current!;
    const start = () => el.getBoundingClientRect().top;
    const saved = reading.row && el.querySelector<HTMLElement>(`[data-row="${CSS.escape(reading.row)}"]`);
    if (saved) {
      el.scrollTop += saved.getBoundingClientRect().top - start() - (reading.top ?? 0);
      onScroll();
    } else toFoot();
    return () => {
      const first = atFoot.current ? undefined :
        [...el.querySelectorAll<HTMLElement>("[data-row]")].find(item => item.getBoundingClientRect().bottom > start());
      reading.row = first?.dataset.row;
      reading.top = first && first.getBoundingClientRect().top - start();
    };
  }, [reading]);

  const nav = session.navigation;
  const visiting = useRef(nav?.marked);
  const { status, refusal } = store.read();
  const ready = !!status?.ready && !refusal;
  useEffect(() => {
    const el = area.current;
    if (!el || !nav || behind || !ready) return;
    let timer: number;
    const report = () => {
      // Coalesce streamed fragments. Recheck focus and geometry at delivery,
      // including after a drawer has covered the conversation.
      clearTimeout(timer);
      timer = window.setTimeout(() => {
        const position = readPosition(nav, {
          ready, focused: document.hasFocus(),
          visible: document.visibilityState === "visible" && el.clientHeight > 0 && !el.closest("[inert]"),
          foot: atFoot.current && el.scrollHeight - el.scrollTop - el.clientHeight < 2,
        }, visiting.current);
        if (position) void store.actions.run(session.id, position, "seen", { mark: visiting.current });
      }, nav.unread ? 0 : 250);
    };
    report();
    window.addEventListener("focus", report, true);
    document.addEventListener("visibilitychange", report);
    return () => {
      clearTimeout(timer);
      window.removeEventListener("focus", report, true);
      document.removeEventListener("visibilitychange", report);
    };
  }, [store, session.id, nav, behind, ready]);

  // The Earlier button can disappear with the next snapshot. Keep the first
  // previously visible row in place through the prepend, even without native
  // scroll anchoring. A paint that only updates the tail doesn't consume it.
  const earlier = async (open: () => Promise<boolean>) => {
    const first = grows?.querySelector<HTMLElement>("[data-row]");
    if (!first || !area.current) return open();
    const saved = { first, top: first.getBoundingClientRect().top - area.current.getBoundingClientRect().top };
    atFoot.current = false;
    anchor.current = saved;
    const opened = await open();
    if (!opened && anchor.current === saved) {
      anchor.current = null;
      onScroll();
    }
    return opened;
  };
  useLayoutEffect(() => {
    const saved = anchor.current, el = area.current;
    if (!saved || !el || saved.first === grows?.querySelector("[data-row]")) return;
    anchor.current = null;
    if (!saved.first.isConnected) return;
    el.scrollTop += saved.first.getBoundingClientRect().top - el.getBoundingClientRect().top - saved.top;
    if (document.activeElement === document.body) el.focus({ preventScroll: true });
    onScroll();
  });

  const toFoot = useCallback(() => {
    anchor.current = null;
    atFoot.current = true;
    setBehind(false);
    const el = area.current;
    if (el) el.scrollTop = el.scrollHeight;
  }, []);
  const onScroll = useCallback(() => {
    const el = area.current;
    if (!el) return;
    atFoot.current = el.scrollHeight - el.scrollTop - el.clientHeight < 2;
    setBehind(!atFoot.current);
  }, []);

  useEffect(() => {
    if (!grows) return;
    const watch = new ResizeObserver(() => {
      const scroller = area.current;
      if (scroller && atFoot.current) scroller.scrollTop = scroller.scrollHeight;
    });
    watch.observe(grows);
    if (area.current) watch.observe(area.current);
    return () => watch.disconnect();
  }, [grows]);

  return { ref: area, content: setGrows, onScroll, behind, toFoot, earlier };
}
