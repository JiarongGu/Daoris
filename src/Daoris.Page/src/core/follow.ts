import { useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";

/// Follow-the-foot scrolling for a transcript: while the reader is at the foot the scroll area follows what grows inside it (a new row, a run card changing a
/// line), and once they scroll up it holds its place and says so (`behind`), with `toFoot` to return. `ref` goes on the scroll area, `content` on what grows in it.
export function useFollow() {
  const area = useRef<HTMLElement | null>(null);
  const [grows, setGrows] = useState<HTMLElement | null>(null);
  const atFoot = useRef(true);
  const [behind, setBehind] = useState(false);
  const anchor = useRef<{ first: HTMLElement; top: number } | null>(null);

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
