import { useCallback, useEffect, useRef, useState } from "react";

/// Follow-the-foot scrolling for a transcript: while the reader is at the foot the scroll area follows what grows inside it (a new row, a run card changing a
/// line), and once they scroll up it holds its place and says so (`behind`), with `toFoot` to return. `ref` goes on the scroll area, `content` on what grows in it.
export function useFollow(): { ref: (el: HTMLElement | null) => void; content: (el: HTMLElement | null) => void; onScroll: () => void; behind: boolean; toFoot: () => void } {
  const area = useRef<HTMLElement | null>(null);
  const [grows, setGrows] = useState<HTMLElement | null>(null);
  const atFoot = useRef(true);
  const [behind, setBehind] = useState(false);

  const toFoot = useCallback(() => {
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

  return { ref: (el) => { area.current = el; }, content: setGrows, onScroll, behind, toFoot };
}
