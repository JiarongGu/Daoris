/*
  贴着什么打开的一层，从开到关：放进顶层、摆好、跟着锚点走、接住焦点、排队等着被关、把焦点还回去。
  各组的下拉、菜单、小面板和选区工具条都从这里来，样子也在这里，自己只管里面。模态对话框用 modal.ts。
*/
import { useLayoutEffect, useRef, type KeyboardEvent, type RefObject, type SyntheticEvent } from "react";
import { firstFocusable, loopFocus, stride } from "./focus.ts";
import { useLatest, useLatestRef, useTypeahead } from "./hooks.ts";
import { enterLayer, followAnchor, heldAbove, viewSize, type FloatingLayer } from "./layers.ts";
import { place, type Box, type PlaceOptions } from "./place.ts";
import { findByPrefix } from "./search.ts";
import { isComposing } from "./utils.ts";
import "./float.css";

/** outside 按了别处，leave 焦点去了别处，gone 它指着的地方不在了。 */
export type FloatClose = "escape" | "outside" | "leave" | "tab" | "gone";
/** 一个元素、一块现算的位置，或屏幕上的一点（右键处）。 */
export type FloatAnchor = Element | Box | { x: number; y: number };
type View = { width: number; height: number };

export interface FloatOptions extends PlaceOptions {
  /**
   * 贴着谁，每次摆放时再问。按在这个元素上不算外面。问不到时停在原处，从没问到过就放在窗口中间。
   * 贴着一点的不会跟着页面走，那一点下面的内容一滚就收起。
   */
  anchor: () => FloatAnchor | null | undefined;
  onClose: (why: FloatClose) => void;
  /** 打开后焦点去哪，默认第一个走得到的。none 留在原处，用于边打字边选、悬停和选区。 */
  focus?: "none" | ((node: HTMLElement) => HTMLElement | null | undefined);
  /** Escape 让里面先用，里面没人用再关。默认由这一层直接接住。 */
  yields?: boolean;
  /** 按在外面也留着。 */
  stay?: boolean;
  /** 焦点去了别处就收起。 */
  leave?: boolean;
  /** Tab 在里面转圈。 */
  loop?: boolean;
  /** 除了自己和锚点，按在这里也不算外面。 */
  keep?: (target: Node) => boolean;
  /** equal 和锚点一样宽，least 至少一样宽，数字是像素。 */
  width?: "equal" | "least" | number;
  /** 最高多少像素。不给就听样式的，地方不够时再压低。 */
  limit?: number;
  /** 量之前先看一眼锚点和窗口。返回真表示这一次由它自己摆好了，例如窄窗口里贴着底边。 */
  lay?: (node: HTMLElement, at: Box | undefined, view: View) => boolean | void;
  /** 按下、点击和不带修饰键的按键不往外传：浮层画在一行里面时，那一行不该当成自己被点了。 */
  sealed?: boolean;
}

export interface FloatProps<T extends HTMLElement> {
  ref: RefObject<T | null>;
  popover: "manual";
  tabIndex: -1;
  /** 浮层的样子。自己的类名接在它后面。 */
  className: string;
  onKeyDown: (event: KeyboardEvent<HTMLElement>) => void;
}

const halt = (event: SyntheticEvent) => event.stopPropagation();
const seal = { onPointerDown: halt, onClick: halt, onDoubleClick: halt, onContextMenu: halt };

function boxOf(from: FloatAnchor | null | undefined): Box | undefined {
  if (!from) return undefined;
  if (from instanceof Element) return from.isConnected ? from.getBoundingClientRect() : undefined;
  return "left" in from ? from : { left: from.x, top: from.y, width: 0, height: 0 };
}

/** 焦点能不能还到这里。 */
const takesBack = (node: Element | null | undefined): node is HTMLElement =>
  node instanceof HTMLElement && node !== document.body && node.isConnected && node.getClientRects().length > 0;

/** 关上一层之后焦点回哪。已经被带去别处的不抢；第一个还在的接住。 */
export function giveBack(from: HTMLElement, took: boolean, ...homes: (Element | null | undefined)[]): void {
  const now = document.activeElement;
  if (!(now && from.contains(now)) && !(took && (!now || now === document.body))) return;
  homes.filter(takesBack).find((home) => !from.contains(home))?.focus({ preventScroll: true });
}

/** 放开高度量出自然的大小。放开的一瞬浏览器会把滚到一半的地方弄回开头，所以先记下再还原。 */
function loosen(node: HTMLElement, limit: number | undefined): () => void {
  const held = node.style.maxHeight
    ? [node, ...node.querySelectorAll<HTMLElement>("*")].flatMap((one) => one.scrollTop > 0 ? [[one, one.scrollTop] as const] : []) : [];
  node.style.maxHeight = limit === undefined ? "" : `${limit}px`;
  return () => { for (const [one, top] of held) one.scrollTop = top; };
}

/** 只在打开时才画出来的元素，把返回的属性交给它。挂上就打开，卸下就关闭。 */
export function useFloat<T extends HTMLElement = HTMLDivElement>(options: FloatOptions): FloatProps<T> {
  const ref = useRef<T>(null);
  const latest = useLatestRef(options);
  const known = useRef<Box>(undefined);

  const settle = useLatest(() => {
    const node = ref.current;
    if (!node) return;
    const { anchor, lay, width, limit, side = "bottom", align = "start", gap = 6, margin, least = 120 } = options;
    const view = viewSize(), at = known.current = boxOf(anchor()) ?? known.current;
    const restore = loosen(node, limit);
    if (lay?.(node, at, view)) {
      node.style.maxHeight = node.style.left = node.style.top = "";
      restore();
      return;
    }
    if (width === "least" && at) node.style.minWidth = `${at.width}px`;
    else if (typeof width === "number" || width === "equal" && at) node.style.width = `${Math.min(typeof width === "number" ? width : at!.width, view.width - 16)}px`;
    const size = { width: node.offsetWidth, height: node.offsetHeight };
    const spot = at ? place(at, size, view, { side, align, gap, margin, least })
      : { left: Math.max(8, (view.width - size.width) / 2), top: Math.max(8, (view.height - size.height) / 2), side, room: view.height - 16 };
    if (size.height > spot.room) {
      node.style.maxHeight = `${spot.room}px`;
      // 有的盒子内边距算在高度之外，多出来的再减掉。
      const over = node.offsetHeight - spot.room;
      if (over > 0) node.style.maxHeight = `${spot.room - over}px`;
    }
    node.style.left = `${spot.left}px`;
    node.style.top = `${spot.top}px`;
    node.dataset.side = spot.side;
    node.dataset.away = String(!!at && (at.top + at.height < 0 || at.top > view.height));
    restore();
  });

  useLayoutEffect(() => {
    const node = ref.current;
    if (!node) return;
    const { anchor, focus = firstFocusable, yields, stay, leave } = latest.current;
    const close = (why: FloatClose) => latest.current.onClose(why);
    const before = document.activeElement, from = anchor(), element = from instanceof Element ? from : null;
    // 指着的那一点下面是什么，要在自己盖上去之前看。
    const under = from && !(from instanceof Element) && !("left" in from) ? document.elementFromPoint(from.x, from.y) : null;
    if (!node.matches(":popover-open")) node.showPopover?.();
    settle();
    if (focus !== "none" && !node.contains(document.activeElement)) (focus(node) ?? node).focus({ preventScroll: true });

    const holds = (target: Node) => {
      const now = latest.current.anchor();
      return node.contains(target) || now instanceof Element && now.contains(target) || !!latest.current.keep?.(target);
    };
    const layer: FloatingLayer = { holds, yields, onEscape: () => close("escape"), onOutside: stay ? undefined : () => close("outside") };
    const away = enterLayer(layer), still = followAnchor(node, element, settle);
    const moved = ({ target }: Event) => { if (target instanceof Node && target !== document && !holds(target) && !heldAbove(layer, target)) close("leave"); };
    const scrolled = ({ target }: Event) => { if (target instanceof Node && target.contains(under)) close("gone"); };
    const resized = () => close("gone");
    if (leave) document.addEventListener("focusin", moved, true);
    if (under) {
      window.addEventListener("scroll", scrolled, { capture: true, passive: true });
      window.addEventListener("resize", resized);
    }
    return () => {
      away();
      still();
      document.removeEventListener("focusin", moved, true);
      window.removeEventListener("scroll", scrolled, { capture: true });
      window.removeEventListener("resize", resized);
      giveBack(node, focus !== "none", before, element);
    };
    // 开合各一次。锚点、大小和内容的变化由 settle 每次重看。
  }, [latest, settle]);
  useLayoutEffect(() => { settle(); });

  const onKeyDown = useLatest((event: KeyboardEvent<HTMLElement>) => {
    if (!event.defaultPrevented && !isComposing(event)) {
      if (event.key === "Escape") { event.preventDefault(); event.stopPropagation(); options.onClose("escape"); }
      // 里层的浮层也在这棵树里，由离焦点最近的那一层处理。
      else if (event.key === "Tab" && options.loop) { event.stopPropagation(); loopFocus(event, event.currentTarget); }
    }
    // 带修饰键的留给应用的全局快捷键。
    if (options.sealed && !event.ctrlKey && !event.metaKey) event.stopPropagation();
  });
  return { ref, className: "du-foundation-float", popover: "manual", tabIndex: -1, onKeyDown, ...(options.sealed ? seal : {}) };
}

const entries = (list: HTMLElement): HTMLElement[] => [...list.querySelectorAll<HTMLElement>("[role^='menuitem']:not(:disabled)")];
const nameOf = (entry: HTMLElement): string | null => entry.dataset.label ?? entry.textContent;

export interface MenuKeyOptions {
  /** 参加走动的各项。默认是所有没停用的 menuitem；写了原因的停用项仍走得到。 */
  items?: (list: HTMLElement) => HTMLElement[];
  onClose: (why: "tab" | "gone") => void;
}

/**
 * 开着的菜单：方向键首尾相接，Home、End、翻页到头，打字跳到那一项（拼音首字母也认），Tab 收起，窗口不在前面了也收起。
 * 只在菜单开着时才挂上的组件里用。放着表单、草稿的面板不要用它：去别的窗口抄一段回来，面板还得在。
 */
export function useMenuKeys({ items = entries, onClose }: MenuKeyOptions): (event: KeyboardEvent<HTMLElement>) => void {
  const typed = useTypeahead(), gone = useLatest(() => onClose("gone"));
  useLayoutEffect(() => {
    window.addEventListener("blur", gone);
    return () => window.removeEventListener("blur", gone);
  }, [gone]);
  return useLatest((event: KeyboardEvent<HTMLElement>) => {
    if (event.defaultPrevented || isComposing(event) || event.ctrlKey || event.metaKey || event.altKey) return;
    if (event.key === "Tab") { event.preventDefault(); onClose("tab"); return; }
    const all = items(event.currentTarget), at = all.indexOf(document.activeElement as HTMLElement);
    const letter = event.key.length === 1 && (event.key !== " " || typed.typing());
    const to = letter ? findByPrefix(all, at, typed(event.key), nameOf) : stride(event.key, at, all.length, { page: all.length });
    if (to === null || !all[to]) return;
    event.preventDefault();
    all[to].focus();
  });
}

export interface MenuFloatOptions extends Omit<FloatOptions, "focus" | "yields" | "leave" | "loop" | "sealed">, Pick<MenuKeyOptions, "items"> {
  /** 从哪一项开始。first 先看有没有勾着的。 */
  from?: "first" | "last" | "none";
}

/** 菜单这种浮层：焦点进到一项上，走动照 useMenuKeys。 */
export function useMenuFloat<T extends HTMLElement = HTMLDivElement>({ from = "first", items = entries, ...options }: MenuFloatOptions): FloatProps<T> {
  const start = (node: HTMLElement) => {
    const all = items(node);
    return from === "last" ? all.at(-1) : all.find((entry) => entry.getAttribute("aria-checked") === "true") ?? all[0];
  };
  const float = useFloat<T>({ ...options, focus: from === "none" ? "none" : start, sealed: true });
  const walk = useMenuKeys({ items, onClose: options.onClose });
  return { ...float, onKeyDown: (event) => { walk(event); float.onKeyDown(event); } };
}
