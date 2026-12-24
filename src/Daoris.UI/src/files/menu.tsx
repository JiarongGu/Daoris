import { useCallback, useEffect, useId, useLayoutEffect, useRef, useState } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import { Icon, renderIcon, type IconSource } from "../foundation/icon.tsx";
import { Button, IconButton, type ButtonLook } from "../foundation/button.tsx";
import { enterLayer, viewSize } from "../foundation/layers.ts";
import { place, type Box } from "../foundation/place.ts";
import "./base.css";
import { findByPrefix, useEvent, useTypeahead } from "./hooks.ts";

export interface FileMenuItem {
  id: string;
  label: string;
  icon?: IconSource;
  /** 右侧的快捷键或补充。 */
  hint?: string;
  /** 不能用的原因写在 hint 里。 */
  disabled?: boolean;
  danger?: boolean;
  /** 写了就是可勾选的一项。 */
  checked?: boolean;
  /** 上方画一条分隔线。 */
  separated?: boolean;
  /** 选了之后菜单不关，用于连续勾选。 */
  keepOpen?: boolean;
  children?: readonly FileMenuItem[];
  onSelect?: () => void;
}

export type MenuAnchor = { x: number; y: number } | HTMLElement;

/** 菜单在按钮下面，子菜单在那一项旁边、第一项和它对齐；放不下翻到另一边，再不行限高自己滚。 */
function settle(menu: HTMLElement, box: Box, mode: "below" | "beside", align: "start" | "end") {
  menu.style.maxHeight = "";
  const size = { width: menu.offsetWidth, height: menu.offsetHeight };
  const spot = mode === "beside"
    ? place({ ...box, top: box.top - 5 }, size, viewSize(), { side: "right", align: "start", gap: -2 })
    : place(box, size, viewSize(), { side: "bottom", align, gap: 4 });
  menu.style.maxHeight = `${spot.room}px`;
  menu.style.left = `${spot.left}px`;
  menu.style.top = `${spot.top}px`;
}

function boxOf(anchor: MenuAnchor): Box {
  if (anchor instanceof HTMLElement) return anchor.getBoundingClientRect();
  return { left: anchor.x, top: anchor.y, width: 0, height: 0 };
}

interface MenuListProps {
  items: readonly FileMenuItem[];
  anchor: MenuAnchor;
  label: string;
  mode?: "below" | "beside";
  align?: "start" | "end";
  /** 打开后焦点落在哪。鼠标划开的子菜单不抢焦点。 */
  focus?: "first" | "last" | "none";
  header?: ReactNode;
  onPick: (item: FileMenuItem) => void;
  /** 整个菜单关掉。 */
  onClose: () => void;
  /** 只退回上一层。 */
  onBack?: () => void;
}

function MenuList({ items, anchor, label, mode = "below", align = "start", focus = "first", header, onPick, onClose, onBack }: MenuListProps) {
  const list = useRef<HTMLDivElement>(null);
  const [sub, setSub] = useState<{ id: string; anchor: HTMLElement; focus: "first" | "none" } | null>(null);
  const hover = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const typed = useTypeahead();

  useLayoutEffect(() => {
    const element = list.current;
    if (!element) return;
    if (!element.matches(":popover-open")) element.showPopover();
    settle(element, boxOf(anchor), mode, align);
  });

  useLayoutEffect(() => {
    if (focus === "none") return;
    const buttons = enabled(list.current);
    (focus === "last" ? buttons.at(-1) : buttons.find((button) => button.getAttribute("aria-checked") === "true") ?? buttons[0] ?? list.current)?.focus();
  }, [focus]);

  useEffect(() => () => clearTimeout(hover.current), []);

  const press = (item: FileMenuItem, element: HTMLElement) => {
    if (item.disabled) return;
    if (item.children) setSub({ id: item.id, anchor: element, focus: "first" });
    else onPick(item);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    event.stopPropagation();
    const buttons = enabled(list.current);
    const at = buttons.indexOf(document.activeElement as HTMLElement);
    const go = (to: number) => {
      event.preventDefault();
      buttons[(to + buttons.length) % buttons.length]?.focus();
    };
    if (event.key === "ArrowDown") go(at + 1);
    else if (event.key === "ArrowUp") go(at === -1 ? buttons.length - 1 : at - 1);
    else if (event.key === "Home" || event.key === "PageUp") go(0);
    else if (event.key === "End" || event.key === "PageDown") go(buttons.length - 1);
    else if (event.key === "ArrowRight") {
      const item = items.find((other) => other.id === buttons[at]?.dataset.id);
      const element = buttons[at];
      if (item?.children && element) {
        event.preventDefault();
        press(item, element);
      }
    } else if (event.key === "ArrowLeft" && onBack) {
      event.preventDefault();
      onBack();
    } else if (event.key === "Escape") {
      event.preventDefault();
      if (onBack) onBack();
      else onClose();
    } else if (event.key === "Tab") {
      event.preventDefault();
      onClose();
    } else if (event.key.length === 1 && event.key !== " " && !event.ctrlKey && !event.metaKey && !event.altKey) {
      const found = findByPrefix(buttons, at, typed(event.key), (button) => [button.dataset.label ?? ""]);
      if (found !== -1) go(found);
    }
  };

  return (
    <div
      ref={list}
      popover="manual"
      role="menu"
      aria-label={label}
      tabIndex={-1}
      className="du-files-menu"
      onKeyDown={onKeyDown}
      onPointerDown={(event) => event.stopPropagation()}
      onClick={(event) => event.stopPropagation()}
      onDoubleClick={(event) => event.stopPropagation()}
      onContextMenu={(event) => {
        event.preventDefault();
        event.stopPropagation();
      }}
    >
      {header && <div className="du-files-menu-header">{header}</div>}
      {items.length === 0 && <div className="du-files-menu-none">这里没有可用的操作</div>}
      {items.map((item) => (
        <div key={item.id} role="none" className="du-files-menu-slot" data-separated={item.separated || undefined}>
          <button
            type="button"
            role={item.checked === undefined ? "menuitem" : "menuitemcheckbox"}
            aria-checked={item.checked}
            aria-disabled={item.disabled || undefined}
            aria-haspopup={item.children ? "menu" : undefined}
            aria-expanded={item.children ? sub?.id === item.id : undefined}
            tabIndex={-1}
            data-id={item.id}
            data-label={item.label}
            data-danger={item.danger || undefined}
            className="du-files-menu-item"
            onClick={(event) => press(item, event.currentTarget)}
            onPointerEnter={(event) => {
              if (event.pointerType !== "mouse") return;
              const element = event.currentTarget;
              if (!item.disabled) element.focus({ preventScroll: true });
              clearTimeout(hover.current);
              hover.current = setTimeout(() => {
                setSub(item.children && !item.disabled ? { id: item.id, anchor: element, focus: "none" } : null);
              }, 140);
            }}
          >
            <span className="du-files-menu-lead" aria-hidden="true">
              {item.checked ? <Icon name="check" /> : renderIcon(item.icon)}
            </span>
            <span className="du-files-menu-text">{item.label}</span>
            {item.hint && <span className="du-files-menu-hint">{item.hint}</span>}
            {item.children && <Icon name="chevronRight" size={12} className="du-files-menu-more" />}
          </button>
          {item.children && sub?.id === item.id && (
            <MenuList
              items={item.children}
              anchor={sub.anchor}
              label={item.label}
              mode="beside"
              focus={sub.focus}
              onPick={onPick}
              onClose={onClose}
              onBack={() => {
                sub.anchor.focus();
                setSub(null);
              }}
            />
          )}
        </div>
      ))}
    </div>
  );
}

function enabled(list: HTMLElement | null): HTMLElement[] {
  if (!list) return [];
  return Array.from(list.querySelectorAll<HTMLElement>(":scope > .du-files-menu-slot > .du-files-menu-item:not([aria-disabled])"));
}

export interface MenuProps {
  items: readonly FileMenuItem[];
  anchor: MenuAnchor;
  label: string;
  align?: "start" | "end";
  focus?: "first" | "last";
  header?: ReactNode;
  onSelect?: (item: FileMenuItem) => void;
  onClose: () => void;
}

/** 一张菜单：画在浏览器顶层，不被滚动区裁掉；关闭后焦点回到原处。 */
export function Menu({ items, anchor, label, align, focus, header, onSelect, onClose }: MenuProps) {
  const frame = useRef<HTMLDivElement>(null);
  const back = useRef<Element | null>(null);
  const close = useEvent(onClose);

  useLayoutEffect(() => {
    back.current = anchor instanceof HTMLElement ? anchor : document.activeElement;
    /* 只在打开时记一次：之后焦点已经在菜单里了。 */
  }, []);

  const dismiss = useCallback(() => {
    if (back.current instanceof HTMLElement) back.current.focus({ preventScroll: true });
    close();
  }, [close]);

  useEffect(() => {
    const inside = (target: Node) => !!frame.current?.contains(target);
    const scrolled = (event: Event) => { if (!(event.target instanceof Node && inside(event.target))) close(); };
    // Escape 由菜单自己接：子菜单里按它只退一层。
    const leave = enterLayer({
      holds: (target) => inside(target) || (anchor instanceof HTMLElement && anchor.contains(target)),
      onOutside: () => close(),
    });
    window.addEventListener("scroll", scrolled, true);
    window.addEventListener("resize", close);
    window.addEventListener("blur", close);
    return () => {
      leave();
      window.removeEventListener("scroll", scrolled, true);
      window.removeEventListener("resize", close);
      window.removeEventListener("blur", close);
    };
  }, [anchor, close]);

  return (
    <div ref={frame} className="du-files-menu-frame">
      <MenuList
        items={items}
        anchor={anchor}
        label={label}
        align={align}
        focus={focus}
        header={header}
        onClose={dismiss}
        onPick={(item) => {
          if (!item.keepOpen) dismiss();
          item.onSelect?.();
          onSelect?.(item);
        }}
      />
    </div>
  );
}

interface OpenMenu {
  anchor: MenuAnchor;
  items: readonly FileMenuItem[];
  label: string;
  header?: ReactNode;
  onSelect?: (item: FileMenuItem) => void;
}

/** 右键菜单：在哪里点开就画在哪里。 */
export function useMenu(): { open: (menu: OpenMenu) => void; close: () => void; isOpen: boolean; node: ReactNode } {
  const [menu, setMenu] = useState<{ serial: number; menu: OpenMenu } | null>(null);
  const count = useRef(0);
  const open = useCallback((next: OpenMenu) => {
    count.current += 1;
    setMenu({ serial: count.current, menu: next });
  }, []);
  const close = useCallback(() => setMenu(null), []);
  return { open, close, isOpen: menu !== null, node: menu && <Menu key={menu.serial} {...menu.menu} onClose={close} /> };
}

export interface MenuButtonProps {
  label: string;
  items: readonly FileMenuItem[];
  onSelect?: (item: FileMenuItem) => void;
  /** 按钮上的字。不写就只有图标。 */
  children?: ReactNode;
  /** 只有图标时默认三个点。 */
  icon?: IconSource;
  trailing?: IconSource;
  variant?: ButtonLook["variant"];
  tone?: ButtonLook["tone"];
  size?: ButtonLook["size"];
  /** 菜单顶上的一句话。 */
  header?: ReactNode;
  align?: "start" | "end";
  disabled?: boolean;
  className?: string;
  title?: string;
}

/** 点开菜单的按钮。菜单开着时项目照常更新，所以能连续勾选。 */
export function MenuButton({ label, items, onSelect, children, icon, trailing, variant = "ghost", tone, size = "md", header, align = "start", disabled, className, title }: MenuButtonProps) {
  const button = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState<"first" | "last" | null>(null);
  const id = useId();
  const trigger = {
    ref: button,
    id,
    variant,
    tone,
    size,
    disabled,
    className,
    "aria-haspopup": "menu" as const,
    "aria-expanded": open !== null,
    onClick: () => setOpen(open ? null : "first"),
    onKeyDown: (event: KeyboardEvent) => {
      if (event.key !== "ArrowDown" && event.key !== "ArrowUp") return;
      event.preventDefault();
      event.stopPropagation();
      setOpen(event.key === "ArrowUp" ? "last" : "first");
    },
  };
  return (
    <>
      {children ? <Button {...trigger} icon={icon} trailing={trailing} hint={title}>{children}</Button> : <IconButton {...trigger} icon={icon ?? "more"} label={label} hint={title} />}
      {open && button.current && (
        <Menu items={items} anchor={button.current} label={label} align={align} focus={open} header={header} onSelect={onSelect} onClose={() => setOpen(null)} />
      )}
    </>
  );
}
