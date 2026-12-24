/** 贴着底部看新内容；人往上翻就停下，翻回底部又跟上。 */
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";
import { useLatest } from "./basics.ts";

const NEAR = 28;

/** `stamp` 一变就再贴一次底。 */
export function useFollow(view: HTMLElement | null, stamp: unknown): { follow: boolean; setFollow: (follow: boolean) => void } {
  const [follow, setFollow] = useState(true);
  const last = useRef(0);
  const stay = useRef(false);
  useLayoutEffect(() => { stay.current = follow; });

  useLayoutEffect(() => {
    if (view && follow) view.scrollTop = view.scrollHeight;
  }, [view, follow, stamp]);

  useEffect(() => {
    if (!view) return;
    last.current = view.scrollTop;
    const scroll = () => {
      const end = view.scrollHeight - view.scrollTop - view.clientHeight < NEAR;
      // 内容变长时也会离开底部，那不算人往上翻；只有位置真的变小才算。
      if (end) setFollow(true);
      else if (view.scrollTop < last.current - 1) setFollow(false);
      last.current = view.scrollTop;
    };
    view.addEventListener("scroll", scroll, { passive: true });
    // 面板自己变高变矮时，仍要贴着底部。
    const observer = new ResizeObserver(() => { if (stay.current) view.scrollTop = view.scrollHeight; });
    observer.observe(view);
    return () => {
      view.removeEventListener("scroll", scroll);
      observer.disconnect();
    };
  }, [view]);

  const change = useCallback((next: boolean) => {
    setFollow(next);
    if (next && view) view.scrollTop = view.scrollHeight;
  }, [view]);
  return { follow, setFollow: change };
}

/** 离末尾不到一屏半时要下一段。要到了还不够，就接着要。 */
export function useNearEnd(view: HTMLElement | null, onMore: (() => void) | undefined): void {
  const more = useLatest(onMore);
  const ask = useCallback(() => {
    if (more.current && view?.clientHeight && view.scrollHeight - view.scrollTop - view.clientHeight < view.clientHeight * 1.5) more.current();
  }, [more, view]);
  useEffect(ask);
  useEffect(() => {
    view?.addEventListener("scroll", ask, { passive: true });
    return () => view?.removeEventListener("scroll", ask);
  }, [ask, view]);
}
