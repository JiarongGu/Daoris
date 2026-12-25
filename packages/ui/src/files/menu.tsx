import { useCallback, useEffect, useId, useRef, useState } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import { Icon, renderIcon, type IconSource } from "../foundation/icon.tsx";
import { Button, IconButton, type ButtonLook } from "../foundation/button.tsx";
import { useMenuFloat } from "../foundation/float.ts";
import type { Box } from "../foundation/place.ts";
import "./base.css";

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

/* 子菜单在那一项旁边、第一项和它对齐。 */
function besides(anchor: MenuAnchor): Box | MenuAnchor {
  if (!(anchor instanceof HTMLElement)) return anchor;
  const { left, top, width, height } = anchor.getBoundingClientRect();
  return { left, top: top - 5, width, height };
}

function MenuList({ items, anchor, label, mode = "below", align = "start", focus = "first", header, onPick, onClose, onBack }: MenuListProps) {
  const [sub, setSub] = useState<{ id: string; anchor: HTMLElement; focus: "first" | "none" } | null>(null);
  const hover = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const beside = mode === "beside";
  const float = useMenuFloat({
    anchor: () => beside ? besides(anchor) : anchor, side: beside ? "right" : "bottom", align, gap: beside ? -2 : 4,
    keep: (target) => anchor instanceof HTMLElement && anchor.contains(target),
    from: focus, items: enabled,
    // 子菜单里按 Escape、点到外面只退这一层；Tab 和窗口失焦整个收起。
    onClose: (why) => { if (onBack && (why === "escape" || why === "outside")) onBack(); else onClose(); },
  });
  useEffect(() => () => clearTimeout(hover.current), []);

  const press = (item: FileMenuItem, element: HTMLElement) => {
    if (item.disabled) return;
    if (item.children) setSub({ id: item.id, anchor: element, focus: "first" });
    else onPick(item);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const on = document.activeElement as HTMLElement;
    const item = event.key === "ArrowRight" ? items.find((other) => other.id === on.dataset.id) : undefined;
    if (item?.children) { event.preventDefault(); press(item, on); }
    else if (event.key === "ArrowLeft" && onBack) { event.preventDefault(); onBack(); }
    float.onKeyDown(event);
  };

  return (
    <div {...float} role="menu" aria-label={label} className="du-files-menu" onKeyDown={onKeyDown}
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
            {item.children && <Icon name="chevronRight" size="xs" className="du-files-menu-more" />}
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
              onBack={() => setSub(null)}
            />
          )}
        </div>
      ))}
    </div>
  );
}

function enabled(list: HTMLElement): HTMLElement[] {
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

/** 一张菜单。关闭后焦点回到原处。 */
export function Menu({ items, anchor, label, align, focus, header, onSelect, onClose }: MenuProps) {
  return (
    <MenuList items={items} anchor={anchor} label={label} align={align} focus={focus} header={header} onClose={onClose}
      onPick={(item) => {
        if (!item.keepOpen) onClose();
        item.onSelect?.();
        onSelect?.(item);
      }}
    />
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
