/** 小菜单：放在浏览器顶层，不会被滚动容器剪掉。 */
import { useCallback, useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { type IconSource, renderIcon } from "../../foundation/icon.tsx";
import { IconButton } from "../../foundation/button.tsx";
import { useTypeahead } from "../../foundation/hooks.ts";
import { enterLayer, viewSize } from "../../foundation/layers.ts";
import { place } from "../../foundation/place.ts";
import { findByPrefix } from "../../foundation/search.ts";
import { Shortcut } from "../../foundation/shortcut.tsx";
import { useLatest } from "../hooks/basics.ts";

export interface MenuAction {
  id: string;
  label: string;
  icon?: IconSource;
  /** 写法同 foundation 的 Shortcut，例如 `mod+c`。 */
  shortcut?: string;
  disabled?: boolean;
  danger?: boolean;
  checked?: boolean;
  onSelect: () => void;
}

export type MenuEntry = MenuAction | "separator";

/** 菜单靠着谁开：一个元素，或屏幕上的一点。 */
export type MenuAnchor = HTMLElement | { x: number; y: number };

/** 把已经放进顶层的浮层摆到锚旁边。 */
export function moveTo(node: HTMLElement, anchor: MenuAnchor, align: "start" | "end"): void {
  const box = anchor instanceof HTMLElement ? anchor.getBoundingClientRect() : { left: anchor.x, top: anchor.y, width: 0, height: 0 };
  // 靠右的按钮让浮层往左展开。
  const right = align === "end" || box.left + node.offsetWidth > window.innerWidth - 8;
  const spot = place(box, { width: node.offsetWidth, height: node.offsetHeight }, viewSize(),
    { side: "bottom", align: right ? "end" : "start", gap: 4 });
  node.style.left = `${spot.left}px`;
  node.style.top = `${spot.top}px`;
}

export function Menu({ anchor, items, label, onClose, header }: {
  anchor: MenuAnchor; items: readonly MenuEntry[]; label: string; onClose: () => void; header?: ReactNode;
}) {
  const root = useRef<HTMLDivElement>(null);
  const close = useLatest(onClose);
  const typed = useTypeahead();

  useLayoutEffect(() => {
    const node = root.current;
    if (!node) return;
    const back = document.activeElement;
    if (!node.matches(":popover-open")) node.showPopover();
    moveTo(node, anchor, "start");
    node.querySelector<HTMLElement>('[role^="menuitem"]:not(:disabled)')?.focus({ preventScroll: true });
    return () => {
      // 焦点还在菜单里（或已随菜单消失）才还回去；选中的动作可能已把它带去别处。
      const now = document.activeElement;
      if ((now === document.body || now === null || node.contains(now)) && back instanceof HTMLElement && back.isConnected) {
        back.focus({ preventScroll: true });
      }
    };
  }, [anchor]);

  useEffect(() => {
    const holds = (target: Node) => !!root.current?.contains(target) || (anchor instanceof HTMLElement && anchor.contains(target));
    const leave = () => close.current();
    const scrolled = (event: Event) => { if (!(event.target instanceof Node && holds(event.target))) leave(); };
    // Escape 由菜单自己接，和 Tab 一起处理。
    const out = enterLayer({ holds, onOutside: leave });
    window.addEventListener("scroll", scrolled, true);
    window.addEventListener("resize", leave);
    window.addEventListener("blur", leave);
    return () => {
      out();
      window.removeEventListener("scroll", scrolled, true);
      window.removeEventListener("resize", leave);
      window.removeEventListener("blur", leave);
    };
  }, [anchor, close]);

  const press = (event: KeyboardEvent) => {
    event.stopPropagation();
    const options = [...(root.current?.querySelectorAll<HTMLElement>('[role^="menuitem"]:not(:disabled)') ?? [])];
    const at = options.indexOf(document.activeElement as HTMLElement);
    let next = -1;
    if (event.key === "ArrowDown") next = (at + 1) % options.length;
    else if (event.key === "ArrowUp") next = (at - 1 + options.length) % options.length;
    else if (event.key === "Home") next = 0;
    else if (event.key === "End") next = options.length - 1;
    else if (event.key === "Escape" || event.key === "Tab") { event.preventDefault(); onClose(); return; }
    else if (event.key.length === 1 && event.key !== " " && !event.ctrlKey && !event.metaKey && !event.altKey) {
      next = findByPrefix(options, at, typed(event.key), (option) => option.textContent);
    } else return;
    event.preventDefault();
    options[next]?.focus();
  };

  return (
    <div ref={root} className="du-developer-menu" role="menu" aria-label={label} popover="manual" onKeyDown={press}>
      {header && <div className="du-developer-menu-header">{header}</div>}
      {items.map((item, index) => item === "separator" ? <hr key={`line-${index}`} /> : (
        <button
          key={item.id} type="button" role={item.checked === undefined ? "menuitem" : "menuitemcheckbox"} tabIndex={-1}
          aria-checked={item.checked} disabled={item.disabled} data-danger={item.danger || undefined}
          onPointerMove={(event) => event.currentTarget.focus({ preventScroll: true })}
          onClick={() => { onClose(); item.onSelect(); }}
        >
          <span className="du-developer-menu-icon">
            {renderIcon(item.checked ? "check" : item.icon, 14)}
          </span>
          <span className="du-developer-menu-label">{item.label}</span>
          {item.shortcut && <Shortcut keys={item.shortcut} plain />}
        </button>
      ))}
    </div>
  );
}

export function MenuButton({ items, label, icon = "more", disabled }: {
  items: readonly MenuEntry[]; label: string; icon?: IconSource; disabled?: boolean;
}) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const close = useCallback(() => setAnchor(null), []);
  return (
    <>
      <IconButton size="sm" icon={icon} label={label} aria-haspopup="menu" aria-expanded={!!anchor} disabled={disabled} onClick={(event) => setAnchor(anchor ? null : event.currentTarget)} onKeyDown={(event) => {
          if (event.key !== "ArrowDown") return;
          event.preventDefault();
          event.stopPropagation();
          setAnchor(event.currentTarget);
        }} />
      {anchor && <Menu anchor={anchor} items={items} label={label} onClose={close} />}
    </>
  );
}
