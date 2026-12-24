/*
  浮在页面上的东西只排一队，后开的在上面，不管它是哪一组的组件。
  Escape 只关最上面一层；按在外面时从上往下关，关到按中的那一层为止。
  里面有自己的 Escape 规矩的层（比如先清空搜索框），不写 onEscape，排进来只为占住位置。
*/
import { isComposing } from "./utils.ts";

export interface FloatingLayer {
  /** 按在这里不算外面：这一层自己，和打开它的控件。 */
  holds: (target: Node) => boolean;
  /** 不写表示这一层自己处理 Escape，它在最上面时这里不插手。 */
  onEscape?: (() => void) | undefined;
  /** 焦点在里面时 Escape 先让里面用，由这一层的 onKeyDown 接着处理；焦点不在里面才由这里接。 */
  yields?: boolean | undefined;
  /** 不写表示按在外面也留着。 */
  onOutside?: (() => void) | undefined;
}

const stack: FloatingLayer[] = [];

function pressed(event: Event) {
  const { target } = event;
  if (target instanceof Node) leaveAround(target);
}

function leaveAround(target: Node) {
  for (const layer of [...stack].reverse()) {
    if (layer.holds(target)) return;
    layer.onOutside?.();
  }
}

function keyed(event: KeyboardEvent) {
  const top = stack.at(-1);
  if (event.key !== "Escape" || event.defaultPrevented || isComposing(event) || !top?.onEscape) return;
  if (top.yields && event.target instanceof Node && event.target !== document.body && top.holds(event.target)) return;
  event.preventDefault();
  event.stopPropagation();
  top.onEscape();
}

/* 点进嵌入的网页时，外面收不到按下，只知道焦点走了。 */
function blurred() {
  setTimeout(() => {
    if (document.activeElement instanceof HTMLIFrameElement) leaveAround(document.activeElement);
  });
}

/** 打开时排进来，返回关上时要调用的函数。放在副作用里。below 是和它同时打开、却该在它上面的那一层。 */
export function enterLayer(layer: FloatingLayer, below?: FloatingLayer): () => void {
  if (stack.length === 0) {
    window.addEventListener("pointerdown", pressed, true);
    window.addEventListener("keydown", keyed, true);
    window.addEventListener("blur", blurred);
  }
  const over = below ? stack.indexOf(below) : -1;
  if (over < 0) stack.push(layer); else stack.splice(over, 0, layer);
  return () => {
    const at = stack.indexOf(layer);
    if (at < 0) return;
    stack.splice(at, 1);
    if (stack.length > 0) return;
    window.removeEventListener("pointerdown", pressed, true);
    window.removeEventListener("keydown", keyed, true);
    window.removeEventListener("blur", blurred);
  };
}

export const anyLayerOpen = (): boolean => stack.length > 0;

/** 模态对话框排进来时用：它下面的都按不到。Escape 里面先用；焦点落在页面上时直接交给 onEscape。 */
export const enterModal = (onEscape: () => void): (() => void) => enterLayer({ holds: () => true, onEscape, yields: true });

/** 自己处理 Escape 的层先问一句：现在最上面是不是我。 */
export const onTop = (layer: FloatingLayer): boolean => stack.at(-1) === layer;

/** 压在这一层上面的，有没有一层接住了这个位置。自己处理外面按压的层先问这一句。 */
export function heldAbove(layer: FloatingLayer, target: Node): boolean {
  const at = stack.indexOf(layer);
  return at >= 0 && stack.slice(at + 1).some((other) => other.holds(target));
}

/** 锚点或浮层动了就重新摆：窗口改变、外面滚动、两者自己变大小。浮层里面的滚动不算。返回停下的函数。 */
export function followAnchor(node: HTMLElement, anchor: Element | null | undefined, settle: () => void): () => void {
  let frame = 0;
  const later = () => { frame ||= requestAnimationFrame(() => { frame = 0; settle(); }); };
  const scrolled = (event: Event) => { if (!(event.target instanceof Node && node.contains(event.target))) later(); };
  // 内容变高变矮要当场重摆，晚一帧会看见它跳一下。
  const sizes = new ResizeObserver(settle);
  sizes.observe(node);
  if (anchor) sizes.observe(anchor);
  window.addEventListener("resize", later);
  window.addEventListener("scroll", scrolled, { capture: true, passive: true });
  return () => {
    cancelAnimationFrame(frame);
    sizes.disconnect();
    window.removeEventListener("resize", later);
    window.removeEventListener("scroll", scrolled, { capture: true });
  };
}

/** 摆放时用的窗口大小，不含滚动条。 */
export const viewSize = (): { width: number; height: number } => ({ width: document.documentElement.clientWidth, height: window.innerHeight });
