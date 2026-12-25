import {
  cloneElement, useEffect, useId, useLayoutEffect, useRef, useState,
  type HTMLAttributes, type KeyboardEvent, type MouseEvent, type ReactElement, type ReactNode, type Ref,
} from "react";
import { createPortal } from "react-dom";
import { chain, cx, Hint, IconButton, isComposing, mergeRefs, renderIcon, Shortcut, useLatest, useSharedWords, type Align, type IconSource, type Side } from "./foundation.ts";
import { useFloat, useMenuFloat, type FloatClose } from "../../foundation/float.ts";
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

export interface MenuAction {
  id: string;
  label: string;
  icon?: IconSource | undefined;
  /** 名字下面一行小字。 */
  detail?: string | undefined;
  shortcut?: string | undefined;
  tone?: "danger" | undefined;
  /** 给了它就是可勾选的一项。 */
  checked?: boolean | undefined;
  /** 现在不能选的原因。有原因的项仍能走到，停下能看到为什么。 */
  disabledReason?: string | undefined;
  onSelect: () => unknown;
}
/** 菜单里的一行：一个动作、一个小标题，或一条分隔线。假值略过，方便按条件拼。 */
export type MenuEntry = MenuAction | { heading: string } | "line" | false | null | undefined;

const isAction = (entry: MenuEntry): entry is MenuAction => typeof entry === "object" && entry !== null && "onSelect" in entry;

/** 去掉假值和多余的分隔线。 */
export function tidyMenu(entries: readonly MenuEntry[]): Exclude<MenuEntry, false | null | undefined>[] {
  const kept: Exclude<MenuEntry, false | null | undefined>[] = [];
  for (const entry of entries) {
    if (!entry || (entry === "line" && (kept.length === 0 || kept.at(-1) === "line"))) continue;
    kept.push(entry);
  }
  while (kept.at(-1) === "line") kept.pop();
  return kept;
}
export const hasActions = (entries: readonly MenuEntry[] | undefined): boolean => Boolean(entries?.some(isAction));

export interface MenuPanelProps {
  label: string;
  entries: readonly MenuEntry[];
  anchor: () => Anchor | null | undefined;
  side?: Side | undefined;
  align?: Align | undefined;
  onClose: () => void;
}

/** 已经打开的菜单。跟着指针的右键菜单直接用它，按钮菜单用 Menu。 */
export function MenuPanel(props: MenuPanelProps) {
  return <Portal><OpenMenu {...props} /></Portal>;
}

function OpenMenu({ label, entries, anchor, side, align, onClose }: MenuPanelProps) {
  const float = useMenuFloat({ anchor, side, align, onClose });
  const rows = tidyMenu(entries);
  return (
    <div {...float} role="menu" aria-label={label} className="du-artifacts-floating du-artifacts-menu">
      {rows.map((row, index) => {
        if (row === "line") return <div key={index} role="separator" className="du-artifacts-menu-line" />;
        if (!isAction(row)) return <div key={index} role="presentation" className="du-artifacts-menu-heading">{row.heading}</div>;
        const blocked = Boolean(row.disabledReason);
        const item = (
          <button key={row.id} type="button" tabIndex={-1} data-label={row.label} data-tone={row.tone}
            role={row.checked === undefined ? "menuitem" : "menuitemcheckbox"} aria-checked={row.checked} aria-disabled={blocked || undefined}
            className="du-artifacts-menu-item" onPointerMove={(event) => event.currentTarget.focus({ preventScroll: true })}
            onClick={() => { if (blocked) return; onClose(); void row.onSelect(); }}>
            <span className="du-artifacts-menu-icon">{renderIcon(row.checked ? "check" : row.icon, "md")}</span>
            <span className="du-artifacts-menu-text">
              <span>{row.label}</span>
              {row.detail && <small>{row.detail}</small>}
            </span>
            {row.shortcut && <Shortcut keys={row.shortcut} plain className="du-artifacts-menu-keys" />}
          </button>
        );
        return blocked ? <Hint key={row.id} content={row.disabledReason} side="right">{item}</Hint> : item;
      })}
    </div>
  );
}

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

export interface MenuProps extends OpenerProps {
  entries: readonly MenuEntry[];
}

/** 按钮加菜单。没有可选的动作时连按钮也不画。 */
export function Menu({ trigger, label, entries, side, align, onOpenChange }: MenuProps) {
  const { anchor, open, change, node } = useOpener(trigger, "menu", onOpenChange);
  if (!hasActions(entries)) return null;
  return (
    <>
      {node}
      {open && <MenuPanel label={label} entries={entries} anchor={() => anchor.current} side={side} align={align} onClose={() => change(false)} />}
    </>
  );
}

/** 右键、Shift+F10 与菜单键打开的菜单。把 onContextMenu 交给那一行，把 menu 画在旁边。 */
export function useContextMenu(label: string, entries: () => readonly MenuEntry[]) {
  const [at, setAt] = useState<Anchor>();
  const onContextMenu = (event: MouseEvent<HTMLElement>) => {
    if (!hasActions(entries())) return;
    event.preventDefault();
    event.stopPropagation();
    const row = event.currentTarget;
    setAt(event.button === 2 ? { x: event.clientX, y: event.clientY } : row);
  };
  const menu = at && <MenuPanel label={label} entries={entries()} anchor={() => at} onClose={() => setAt(undefined)} />;
  return { onContextMenu, menu };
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
