import { useEffect, useRef } from "react";
import { announce } from "./shared.ts";

/**
 * 一步换到下一步时，刚按过的按钮常常已经不在了。这时把焦点放到这块区域上，并念出新的处境；
 * 焦点还在别处好好的就不抢。第一次出现时什么也不做。
 */
export function usePhase<T extends HTMLElement = HTMLDivElement>(phase: string, said?: string) {
  const box = useRef<T>(null), last = useRef(phase), held = useRef(false);
  // 记下换之前焦点在不在里面：换完之后再看就晚了。
  const watch = { onFocus: () => { held.current = true; }, onBlur: (event: { relatedTarget: EventTarget | null; currentTarget: Element }) => { if (event.relatedTarget) held.current = event.currentTarget.contains(event.relatedTarget as Node); } };
  useEffect(() => {
    if (last.current === phase) return;
    last.current = phase;
    if (said) announce(said);
    const now = document.activeElement;
    // 等待时没有按钮，焦点先停在这块区域上；下一步有了按钮就接着交给它。
    if (held.current && (!now || now === document.body || now === box.current)) (box.current?.querySelector<HTMLElement>("[data-start]") ?? box.current)?.focus({ preventScroll: true });
  }, [phase, said]);
  return { ref: box, tabIndex: -1, ...watch };
}
