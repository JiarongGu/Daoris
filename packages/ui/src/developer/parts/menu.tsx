/** 小菜单：放在浏览器顶层，不会被滚动容器剪掉。 */
import { useCallback, useState, type ReactNode } from "react";
import { type IconSource, renderIcon } from "../../foundation/icon.tsx";
import { IconButton } from "../../foundation/button.tsx";
import { useMenuFloat } from "../../foundation/float.ts";
import { Shortcut } from "../../foundation/shortcut.tsx";
import "../styles/base.css";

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

export function Menu({ anchor, items, label, onClose, header }: {
  anchor: MenuAnchor; items: readonly MenuEntry[]; label: string; onClose: () => void; header?: ReactNode;
}) {
  const float = useMenuFloat({ anchor: () => anchor, gap: 4, onClose });
  return (
    <div {...float} className="du-developer-menu" role="menu" aria-label={label}>
      {header && <div className="du-developer-menu-header">{header}</div>}
      {items.map((item, index) => item === "separator" ? <hr key={`line-${index}`} /> : (
        <button
          key={item.id} type="button" role={item.checked === undefined ? "menuitem" : "menuitemcheckbox"} tabIndex={-1}
          aria-checked={item.checked} disabled={item.disabled} data-danger={item.danger || undefined}
          onPointerMove={(event) => event.currentTarget.focus({ preventScroll: true })}
          onClick={() => { onClose(); item.onSelect(); }}
        >
          <span className="du-developer-menu-icon">
            {renderIcon(item.checked ? "check" : item.icon, "sm")}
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
