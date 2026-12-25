import {
  cloneElement, useEffect, useId, useLayoutEffect, useRef, useState,
  type HTMLAttributes, type KeyboardEvent, type MouseEvent, type ReactElement, type ReactNode, type Ref,
} from "react";
import { createPortal } from "react-dom";
import { chain, cx, IconButton, isComposing, mergeRefs, useLatest, useSharedWords, type Align, type Side } from "./foundation.ts";
import { useFloat, type FloatClose } from "../../foundation/float.ts";
import { useModal } from "../../foundation/modal.ts";
import type { Rect } from "../types.ts";
import "./overlay.css";

/* 浮层不留在原处：原处的样式会漏进来，列表里也放不下一个 div。挪到最近的主题范围或对话框里，颜色和可点性都不变。 */
function Portal({ children }: { children: ReactNode }) {
  const marker = useRef<HTMLSpanElement>(null);
  const [home, setHome] = useState<Element>();
  useLayoutEffect(() => {
    const near = marker.current?.closest("dialog, [data-theme]");
    setHome(near && near !== document.documentElement ? near : document.body);
  }, []);
  return home ? createPortal(children, home) : <span ref={marker} hidden />;
}

export type Anchor = Element | Rect | { x: number; y: number };

export interface FloatingProps extends Omit<HTMLAttributes<HTMLDivElement>, "role"> {
  anchor: () => Anchor | null | undefined;
  side?: Side | undefined;
  align?: Align | undefined;
  gap?: number | undefined;
  /** 打开后焦点去哪里。none 留在原处，适合跟着选区出现的工具条。 */
  focus?: "first" | "panel" | "none" | undefined;
  onClose: (reason: FloatClose) => void;
  role?: "dialog" | "toolbar" | undefined;
  label: string;
}

/** 贴着锚点、浮在最上面的一块。挂上就打开，卸下就关闭，焦点还给原来的地方。 */
export function Floating(props: FloatingProps) {
  return <Portal><OpenFloating {...props} /></Portal>;
}

function OpenFloating({ anchor, side, align, gap, focus = "panel", onClose, role = "dialog", label, className, children, ...rest }: FloatingProps) {
  const float = useFloat({ anchor, side, align, gap, onClose, focus: focus === "first" ? undefined : focus === "panel" ? (node) => node : "none", sealed: true });
  return (
    <div {...rest} {...float} role={role} aria-label={label} className={cx("du-artifacts-floating", className)} onKeyDown={(event) => { rest.onKeyDown?.(event); float.onKeyDown(event); }}>
      {children}
    </div>
  );
}

/* ---------- 菜单 ---------- */

type TriggerProps = HTMLAttributes<HTMLElement> & { ref?: Ref<HTMLElement> };

interface OpenerProps {
  /** 打开它的那个按钮，要接收 ref 与事件。 */
  trigger: ReactElement;
  label: string;
  side?: Side | undefined;
  align?: Align | undefined;
  onOpenChange?: ((open: boolean) => void) | undefined;
}

function useOpener(trigger: ReactElement, kind: "menu" | "dialog", onOpenChange: ((open: boolean) => void) | undefined) {
  const element = trigger as ReactElement<TriggerProps>;
  const anchor = useRef<HTMLElement>(null);
  const [open, setOpen] = useState(false);
  const change = (next: boolean) => { setOpen(next); onOpenChange?.(next); };
  const node = cloneElement(element, {
    ref: mergeRefs<HTMLElement>(anchor, element.props.ref),
    "aria-haspopup": kind,
    "aria-expanded": open,
    onClick: chain(element.props.onClick, (event: MouseEvent) => { event.stopPropagation(); change(!open); }),
    onKeyDown: chain(element.props.onKeyDown, (event: KeyboardEvent) => {
      if (kind !== "menu" || open || (event.key !== "ArrowDown" && event.key !== "ArrowUp")) return;
      event.preventDefault();
      event.stopPropagation();
      change(true);
    }),
  });
  return { anchor, open, change, node };
}

export interface PopoverProps extends OpenerProps {
  className?: string | undefined;
  children: ReactNode | ((close: () => void) => ReactNode);
}

/** 按钮加一块可以放表单、列表的浮层。 */
export function Popover({ trigger, label, side, align, className, children, onOpenChange }: PopoverProps) {
  const { anchor, open, change, node } = useOpener(trigger, "dialog", onOpenChange);
  const close = () => change(false);
  return (
    <>
      {node}
      {open && (
        <Floating anchor={() => anchor.current} side={side} align={align} focus="first" label={label} className={cx("du-artifacts-popover", className)} onClose={close}>
          {typeof children === "function" ? children(close) : children}
        </Floating>
      )}
    </>
  );
}

/* ---------- 对话框 ---------- */

export interface DialogProps {
  open: boolean;
  onClose: () => void;
  title: ReactNode;
  description?: ReactNode;
  size?: "sm" | "md" | "lg" | "xl" | undefined;
  /** 底部左侧的补充说明或次要动作。 */
  aside?: ReactNode;
  footer?: ReactNode;
  /** 正在进行，不能关。 */
  busy?: boolean | undefined;
  /** 有还没保存的内容，点外面不关。 */
  sticky?: boolean | undefined;
  className?: string | undefined;
  children?: ReactNode;
}

export function Dialog(props: DialogProps) {
  return props.open ? <Portal><OpenDialog {...props} /></Portal> : null;
}

function OpenDialog({ onClose, title, description, size = "md", aside, footer, busy, sticky, className, children }: DialogProps) {
  const id = useId();
  const words = useSharedWords();
  const leave = () => { if (!busy) onClose(); };
  const modal = useModal({
    onLeave: leave, outside: !sticky,
    focus: (node) => node.querySelector<HTMLElement>(".du-artifacts-dialog-body :is(input, textarea, select):not(:disabled)") ?? node.querySelector<HTMLElement>(".du-artifacts-dialog-card"),
  });
  return (
    <dialog {...modal} aria-labelledby={`${id}-title`} {...(description ? { "aria-describedby": `${id}-about` } : {})}
      className={cx("du-artifacts-dialog", `du-artifacts-dialog-${size}`, className)}>
      <div className="du-artifacts-dialog-card" tabIndex={-1}>
        <header className="du-artifacts-dialog-head">
          <div>
            <h2 id={`${id}-title`}>{title}</h2>
            {description && <p id={`${id}-about`}>{description}</p>}
          </div>
          <IconButton icon="close" label={words.close} size="sm" disabled={busy} onClick={leave} />
        </header>
        <div className="du-artifacts-dialog-body">{children}</div>
        {(footer || aside) && (
          <footer className="du-artifacts-dialog-foot">
            <div className="du-artifacts-dialog-aside">{aside}</div>
            {footer}
          </footer>
        )}
      </div>
    </dialog>
  );
}

/** 页面级快捷键。输入法选字时不响应；焦点在输入框里时，只响应带修饰键的。 */
export function useKeys(active: boolean, onKey: (event: globalThis.KeyboardEvent) => void) {
  const latest = useLatest(onKey);
  useEffect(() => {
    if (!active) return;
    const listen = (event: globalThis.KeyboardEvent) => { if (!event.defaultPrevented && !isComposing(event)) latest(event); };
    document.addEventListener("keydown", listen);
    return () => document.removeEventListener("keydown", listen);
  }, [active, latest]);
}

export { isTyping } from "../../foundation/focus.ts";
