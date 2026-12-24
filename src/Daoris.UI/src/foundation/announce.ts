import { useCallback, useState } from "react";

/* 全页共用的两块读屏播报区，第一次用到时才建。 */
const regions = new Map<"polite" | "assertive", HTMLElement>();
let turn = 0;

function regionOf(level: "polite" | "assertive"): HTMLElement {
  const known = regions.get(level);
  if (known?.isConnected) return known;
  const region = document.createElement("div");
  region.setAttribute("aria-live", level);
  region.setAttribute("aria-atomic", "true");
  region.className = "du-foundation-hidden";
  region.style.cssText = "position:fixed;width:1px;height:1px;overflow:hidden;clip-path:inset(50%)";
  document.body.append(region);
  regions.set(level, region);
  return region;
}

/** 让读屏说一句话，画面不变。assertive 会打断正在读的内容，只用于失败。 */
export function announce(text: string, level: "polite" | "assertive" = "polite"): void {
  if (typeof document === "undefined" || !text) return;
  const region = regionOf(level);
  const own = ++turn;
  region.textContent = "";
  // 先清空再写，连着两次同样的话也会读出来。
  setTimeout(() => { if (own === turn || !region.textContent) region.textContent = text; }, 60);
}

/** 自己带播报区的组件用：把返回的文字放进 aria-live 的元素。同一句连说两次时补一个空白，否则读屏不会再念。 */
export function useAnnouncer(): [string, (text: string) => void] {
  const [text, setText] = useState("");
  const say = useCallback((next: string) => setText((last) => (last === next ? `${next}\u00a0` : next)), []);
  return [text, say];
}
