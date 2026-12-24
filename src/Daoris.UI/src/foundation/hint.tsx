import {
  Children, cloneElement, useCallback, useEffect, useId, useLayoutEffect, useMemo, useRef, useState,
  type FocusEvent, type HTMLAttributes, type PointerEvent, type ReactElement, type ReactNode, type Ref,
} from "react";
import { place, type Align, type Side } from "./place.ts";
import { ariaShortcut, Shortcut } from "./shortcut.tsx";
import { mergeProps } from "./slot.ts";
import { chain, mergeRefs } from "./utils.ts";
import "./hint.css";

export interface HintProps extends Omit<HTMLAttributes<HTMLElement>, "content" | "children"> {
  /** 一句短话。里面不能放可以点的东西，那是气泡的事。 */
  content: ReactNode;
  /** 跟在后面的快捷键，写法同 Shortcut。读屏另外从控件上听到它。 */
  shortcut?: string | undefined;
  side?: Side | undefined;
  align?: Align | undefined;
  /** 指针停多久才出现，毫秒。刚看过另一条提示时立即出现。 */
  delay?: number;
  disabled?: boolean | undefined;
  /** 触发提示的那个元素，只能一个，并且要接收 ref 与事件。 */
  children: ReactElement;
  ref?: Ref<HTMLElement> | undefined;
}

type AnchorProps = HTMLAttributes<HTMLElement> & { ref?: Ref<HTMLElement> };

/* 刚关掉一条提示，移到旁边的按钮时不用再等。 */
let lastClosed = -Infinity;
const WARM = 350;
/* 同一时刻只留一条。键盘走到一个、指针停在另一个时，后出现的那条顶掉先前的。 */
let showing: (() => void) | undefined;

/**
 * 停一会儿或键盘走到时出现的一句话。触摸时不出现，只有点了不能按的按钮才说原因。
 * 菜单、气泡可以直接拿它当触发器：套上来的属性与引用都转给里面的控件，弹层开着时提示让开。
 */
export function Hint({ content, shortcut, side = "top", align = "center", delay = 500, disabled, children, ref: outerRef, ...given }: HintProps) {
  const child = Children.only(children) as ReactElement<AnchorProps>;
  const theirRef = child.props.ref;
  const anchor = useRef<HTMLElement>(null);
  const tip = useRef<HTMLSpanElement>(null);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const [open, setOpen] = useState(false);
  const id = useId();
  const ref = useMemo(() => mergeRefs<HTMLElement>(anchor, theirRef, outerRef), [theirRef, outerRef]);
  const props: AnchorProps = mergeProps(child.props as Record<string, unknown>, given);

  const empty = content === undefined || content === null || content === "" || content === false;
  // 只有弹出来的东西会挡在旁边；收起与展开一栏的按钮，展开着也要说得出自己是什么。
  const expanded = Boolean(props["aria-haspopup"]) && String(props["aria-expanded"]) === "true";
  const shown = open && !disabled && !empty && !expanded;

  const visible = useRef(false);
  useLayoutEffect(() => { visible.current = shown; }, [shown]);
  const close = useCallback(() => {
    clearTimeout(timer.current);
    if (visible.current) lastClosed = performance.now();
    visible.current = false;
    setOpen(false);
  }, []);
  useEffect(() => {
    if (!shown) return;
    if (showing !== close) showing?.();
    showing = close;
    return () => { if (showing === close) showing = undefined; };
  }, [shown, close]);
  const openAfter = (wait: number) => {
    clearTimeout(timer.current);
    timer.current = setTimeout(() => setOpen(true), performance.now() - lastClosed < WARM ? 0 : wait);
  };
  useEffect(() => () => clearTimeout(timer.current), []);

  useLayoutEffect(() => {
    const at = anchor.current;
    const node = tip.current;
    if (!shown || !at || !node) return;
    node.showPopover?.();
    const spot = place(at.getBoundingClientRect(), { width: node.offsetWidth, height: node.offsetHeight },
      { width: document.documentElement.clientWidth, height: window.innerHeight }, { side, align });
    node.style.left = `${spot.left}px`;
    node.style.top = `${spot.top}px`;
    node.dataset.side = spot.side;
  }, [shown, side, align, content, shortcut]);

  useEffect(() => {
    if (!shown) return;
    const onKey = (event: KeyboardEvent) => { if (event.key === "Escape") close(); };
    const onPress = (event: Event) => { if (event.target instanceof Node && !anchor.current?.contains(event.target)) close(); };
    const onScroll = (event: Event) => { if (event.target instanceof Node && event.target.contains(anchor.current)) close(); };
    document.addEventListener("keydown", onKey, true);
    document.addEventListener("pointerdown", onPress, true);
    document.addEventListener("scroll", onScroll, true);
    window.addEventListener("resize", close);
    window.addEventListener("blur", close);
    return () => {
      document.removeEventListener("keydown", onKey, true);
      document.removeEventListener("pointerdown", onPress, true);
      document.removeEventListener("scroll", onScroll, true);
      window.removeEventListener("resize", close);
      window.removeEventListener("blur", close);
    };
  }, [shown, close]);

  const repeats = typeof content === "string" && content === props["aria-label"];
  const describedBy = [props["aria-describedby"], shown && !repeats && id].filter(Boolean).join(" ");
  return (
    <>
      {cloneElement(child, {
        ...props,
        ref,
        "aria-keyshortcuts": props["aria-keyshortcuts"] ?? ariaShortcut(shortcut),
        onPointerEnter: chain(props.onPointerEnter, (event: PointerEvent<HTMLElement>) => { if (event.pointerType !== "touch") openAfter(delay); }),
        onPointerLeave: chain(props.onPointerLeave, (event: PointerEvent<HTMLElement>) => { if (event.pointerType !== "touch") close(); }),
        onPointerDown: chain(props.onPointerDown, close),
        // 手指没有悬停可用：点一下不能按的按钮，就把原因说出来，点别处收起。
        onPointerUp: chain(props.onPointerUp, (event: PointerEvent<HTMLElement>) => {
          if (event.pointerType === "touch" && String(props["aria-disabled"]) === "true" && !props["aria-busy"]) setOpen(true);
        }),
        onFocus: chain(props.onFocus, (event: FocusEvent<HTMLElement>) => {
          // 从菜单、对话框里退回来的焦点，不是在问这个按钮是什么。
          const layer = event.relatedTarget instanceof Element && event.relatedTarget.closest("[role='menu'], [role='listbox'], [role='dialog'], [popover]");
          const back = layer && !layer.contains(event.target);
          if (!back && event.target.matches(":focus-visible")) openAfter(120);
        }),
        onBlur: chain(props.onBlur, close),
        ...(describedBy ? { "aria-describedby": describedBy } : {}),
      })}
      {shown && (
        <span ref={tip} id={id} role="tooltip" popover="manual" className="du-foundation-hint">
          <span>{content}</span>
          {shortcut && <Shortcut keys={shortcut} plain />}
        </span>
      )}
    </>
  );
}
