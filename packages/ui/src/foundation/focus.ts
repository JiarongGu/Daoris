/* 焦点能去哪里、方向键往哪走、哪里正在打字。对话框、浮层和菜单都问这里。 */
import { clamp } from "./utils.ts";

const reachable = 'a[href], button, input:not([type="hidden"]), select, textarea, summary, [contenteditable="true"], [tabindex]';

const open = (node: HTMLElement): boolean =>
  node.tabIndex >= 0 && !node.matches(":disabled") && node.getClientRects().length > 0 && !node.closest("[inert]");

/** Tab 能走到的元素，按页面里的先后。停用的、看不见的、被对话框挡住的不算。 */
export const focusables = (root: ParentNode): HTMLElement[] => [...root.querySelectorAll<HTMLElement>(reachable)].filter(open);

/** 打开一层之后焦点先去哪：写了 data-autofocus 的，没有就是第一个走得到的。 */
export function firstFocusable(root: ParentNode): HTMLElement | null {
  const chosen = root.querySelector<HTMLElement>("[data-autofocus]");
  if (chosen) return chosen;
  for (const node of root.querySelectorAll<HTMLElement>(reachable)) if (open(node)) return node;
  return null;
}

/** 让 Tab 在一块里转圈。返回真表示已经处理。 */
export function loopFocus(event: { shiftKey: boolean; preventDefault: () => void }, root: HTMLElement): boolean {
  const all = focusables(root);
  const at = document.activeElement;
  const edge = event.shiftKey ? all[0] : all.at(-1);
  if (all.length > 0 && at !== edge && at !== root) return false;
  if (all.length > 0 && at === root && !event.shiftKey) return false;
  event.preventDefault();
  ((event.shiftKey ? all.at(-1) : all[0]) ?? root).focus();
  return true;
}

export interface Stride {
  orientation?: "horizontal" | "vertical" | "both";
  /** 到头之后回到另一端，默认是。 */
  loop?: boolean;
  /** 一页有几项；给了才认 PageUp 和 PageDown。 */
  page?: number | undefined;
}

/** 方向键、Home、End、翻页在一列里走到第几项；不归它管的键是 null。at 为 -1 表示还没有当前项。 */
export function stride(key: string, at: number, count: number, { orientation = "vertical", loop = true, page }: Stride = {}): number | null {
  if (!count) return null;
  const upright = orientation !== "horizontal";
  const across = orientation !== "vertical";
  const move = (by: 1 | -1) => {
    if (at < 0) return by > 0 ? 0 : count - 1;
    return loop ? (at + by + count) % count : clamp(at + by, 0, count - 1);
  };
  if ((upright && key === "ArrowDown") || (across && key === "ArrowRight")) return move(1);
  if ((upright && key === "ArrowUp") || (across && key === "ArrowLeft")) return move(-1);
  if (key === "Home") return 0;
  if (key === "End") return count - 1;
  if (page && key === "PageDown") return Math.min(Math.max(at, 0) + page, count - 1);
  if (page && key === "PageUp") return Math.max(at - page, 0);
  return null;
}

/** 正在打字的地方，单键快捷键要让开。滑块、勾选框和按钮不算。 */
export function isTyping(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false;
  if (target.isContentEditable || target instanceof HTMLTextAreaElement || target instanceof HTMLSelectElement) return true;
  return target instanceof HTMLInputElement && !/^(?:button|checkbox|radio|range|color|file|image|reset|submit)$/.test(target.type);
}
