import {
  cloneElement, useEffect, useId, useLayoutEffect, useRef, useState,
  type HTMLAttributes, type KeyboardEvent, type MouseEvent, type ReactElement, type ReactNode, type Ref, type SyntheticEvent,
} from "react";
import { createPortal } from "react-dom";
import { chain, cx, Hint, IconButton, isComposing, mergeRefs, place, renderIcon, Shortcut, useLatest, useSharedWords, type Align, type IconSource, type Side } from "./foundation.ts";
import { firstFocusable } from "../../foundation/focus.ts";
import { enterLayer, enterModal, followAnchor, viewSize } from "../../foundation/layers.ts";
import { findByPrefix } from "../../foundation/search.ts";
import { useTypeahead } from "../../foundation/hooks.ts";
import type { Rect } from "../types.ts";
import "./overlay.css";

type CloseReason = "escape" | "outside" | "done";

const quiet = (event: SyntheticEvent) => event.stopPropagation();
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

export type Anchor = Element | Rect;

export interface FloatingProps extends Omit<HTMLAttributes<HTMLDivElement>, "role"> {
  anchor: () => Anchor | null | undefined;
  side?: Side | undefined;
  align?: Align | undefined;
  gap?: number | undefined;
  /** 打开后焦点去哪里。none 留在原处，适合跟着选区出现的工具条。 */
  focus?: "first" | "panel" | "none" | undefined;
  onClose: (reason: CloseReason) => void;
  role?: "dialog" | "menu" | "toolbar" | "listbox" | undefined;
  label: string;
  ref?: Ref<HTMLDivElement> | undefined;
}

/** 贴着锚点、浮在最上面的一块。挂上就打开，卸下就关闭，焦点还给原来的地方。 */
export function Floating(props: FloatingProps) {
  return <Portal><OpenFloating {...props} /></Portal>;
}

function OpenFloating({ anchor, side = "bottom", align = "start", gap = 6, focus = "panel", onClose, role = "dialog", label, className, children, ref, ...rest }: FloatingProps) {
  const panel = useRef<HTMLDivElement>(null);
  const getAnchor = useLatest(anchor);
  const close = useLatest(onClose);

  useLayoutEffect(() => {
    const node = panel.current;
    if (!node) return;
    const before = document.activeElement;
    if (!node.matches(":popover-open")) node.showPopover();

    const settle = () => {
      const at = getAnchor();
      if (!at) return;
      const box = at instanceof Element ? at.getBoundingClientRect() : at;
      node.style.maxHeight = "";
      const spot = place(box, { width: node.offsetWidth, height: node.offsetHeight }, viewSize(), { side, align, gap, least: 140 });
      if (node.offsetHeight > spot.room) node.style.maxHeight = `${spot.room}px`;
      node.style.left = `${spot.left}px`;
      node.style.top = `${spot.top}px`;
      node.dataset.side = spot.side;
    };
    settle();
    const element = () => { const now = getAnchor(); return now instanceof Element ? now : null; };
    const still = followAnchor(node, element(), settle);

    if (focus !== "none") {
      // 菜单里的项不在 Tab 的路上，要按角色找。
      const first = focus !== "first" ? null : role === "menu" ? node.querySelector<HTMLElement>("[role^=menuitem]") : firstFocusable(node);
      (first ?? node).focus({ preventScroll: true });
    }
    const leave = enterLayer({
      holds: (target) => node.contains(target) || !!element()?.contains(target),
      onEscape: () => close("escape"),
      onOutside: () => close("outside"),
    });
    return () => {
      leave();
      still();
      if (node.contains(document.activeElement) && before instanceof HTMLElement && before.isConnected) before.focus({ preventScroll: true });
    };
  }, [side, align, gap, focus, role, getAnchor, close]);

  return (
    <div {...rest} ref={mergeRefs(panel, ref)} popover="manual" role={role} aria-label={label} tabIndex={-1}
      className={cx("du-artifacts-floating", className)} onClick={chain(rest.onClick, quiet)} onDoubleClick={quiet} onContextMenu={quiet}
      onKeyDown={chain(rest.onKeyDown, quiet)}>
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
export function MenuPanel({ label, entries, anchor, side, align, onClose }: MenuPanelProps) {
  const panel = useRef<HTMLDivElement>(null);
  const typed = useTypeahead();
  const rows = tidyMenu(entries);
  const items = () => [...(panel.current?.querySelectorAll<HTMLButtonElement>("[role^=menuitem]") ?? [])];

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (isComposing(event)) return;
    const all = items();
    const at = all.indexOf(document.activeElement as HTMLButtonElement);
    const go = (to: number) => { event.preventDefault(); all[(to + all.length) % all.length]?.focus(); };
    if (event.key === "Tab") { event.preventDefault(); onClose(); }
    else if (event.key === "ArrowDown") go(at + 1);
    else if (event.key === "ArrowUp") go(at < 0 ? all.length - 1 : at - 1);
    else if (event.key === "Home") go(0);
    else if (event.key === "End") go(all.length - 1);
    else if (event.key.length === 1 && event.key !== " " && !event.ctrlKey && !event.metaKey && !event.altKey) {
      all[findByPrefix(all, at, typed(event.key), (item) => item.dataset.name)]?.focus();
    }
  };

  return (
    <Floating ref={panel} anchor={anchor} side={side} align={align} focus="first" role="menu" label={label} className="du-artifacts-menu" onClose={onClose} onKeyDown={onKeyDown}>
      {rows.map((row, index) => {
        if (row === "line") return <div key={index} role="separator" className="du-artifacts-menu-line" />;
        if (!isAction(row)) return <div key={index} role="presentation" className="du-artifacts-menu-heading">{row.heading}</div>;
        const blocked = Boolean(row.disabledReason);
        const item = (
          <button key={row.id} type="button" tabIndex={-1} data-name={row.label} data-tone={row.tone}
            role={row.checked === undefined ? "menuitem" : "menuitemcheckbox"} aria-checked={row.checked} aria-disabled={blocked || undefined}
            className="du-artifacts-menu-item" onPointerMove={(event) => event.currentTarget.focus({ preventScroll: true })}
            onClick={() => { if (blocked) return; onClose(); void row.onSelect(); }}>
            <span className="du-artifacts-menu-icon">{renderIcon(row.checked ? "check" : row.icon, 16)}</span>
            <span className="du-artifacts-menu-text">
              <span>{row.label}</span>
              {row.detail && <small>{row.detail}</small>}
            </span>
            {row.shortcut && <Shortcut keys={row.shortcut} plain className="du-artifacts-menu-keys" />}
          </button>
        );
        return blocked ? <Hint key={row.id} content={row.disabledReason} side="right">{item}</Hint> : item;
      })}
    </Floating>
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
    setAt(event.button === 2 ? { left: event.clientX, top: event.clientY, width: 0, height: 0 } : row);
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
  const node = useRef<HTMLDialogElement>(null);
  const pressed = useRef(false);
  const id = useId();
  const words = useSharedWords();

  useLayoutEffect(() => {
    const dialog = node.current;
    if (!dialog) return;
    const before = document.activeElement;
    if (!dialog.open) dialog.showModal();
    const away = enterModal();
    const body = dialog.querySelector(".du-artifacts-dialog-body");
    (dialog.querySelector<HTMLElement>("[data-autofocus]") ?? body?.querySelector<HTMLElement>("input:not(:disabled), textarea:not(:disabled), select:not(:disabled)") ?? dialog.querySelector<HTMLElement>(".du-artifacts-dialog-card"))
      ?.focus({ preventScroll: true });
    return () => {
      away();
      dialog.close();
      if (before instanceof HTMLElement && before.isConnected) before.focus({ preventScroll: true });
    };
  }, []);

  const leave = () => { if (!busy) onClose(); };
  return (
    <dialog ref={node} aria-labelledby={`${id}-title`} {...(description ? { "aria-describedby": `${id}-about` } : {})}
      className={cx("du-artifacts-dialog", `du-artifacts-dialog-${size}`, className)}
      onCancel={(event) => { if (event.target !== event.currentTarget) return; event.preventDefault(); leave(); }}
      onKeyDown={(event) => {
        event.stopPropagation();
        if (event.key === "Escape" && !event.defaultPrevented && !isComposing(event)) { event.preventDefault(); leave(); }
      }}
      onPointerDown={(event) => { pressed.current = event.target === event.currentTarget; }}
      onClick={(event) => {
        event.stopPropagation();
        if (event.target === event.currentTarget && pressed.current && !sticky) leave();
      }}>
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
