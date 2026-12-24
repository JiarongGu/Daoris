import { useLayoutEffect, useRef, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { firstFocusable } from "../../foundation/focus.ts";
import { useLatest, useRoving, useTypeahead } from "../../foundation/hooks.ts";
import { Icon, renderIcon, type IconSource } from "../../foundation/icon.tsx";
import { enterLayer, followAnchor, viewSize } from "../../foundation/layers.ts";
import { place, type Align, type Box, type Side } from "../../foundation/place.ts";
import { findByPrefix } from "../../foundation/search.ts";
import { cx, isComposing } from "../../foundation/utils.ts";

export type { Align, Side };
interface Spot { side?: Side | undefined; align?: Align | undefined }
/** 挂在一个元素旁，或屏幕上的一个点（右键菜单）。 */
export type Anchor = Element | { x: number; y: number };

const boxOf = (anchor: Anchor): Box => anchor instanceof Element ? anchor.getBoundingClientRect() : { left: anchor.x, top: anchor.y, width: 0, height: 0 };

/* 两边都放不下时压低高度，让浮层自己滚。 */
function usePlace(node: RefObject<HTMLElement | null>, anchor: Anchor | null, { side = "bottom", align = "start" }: Spot) {
  useLayoutEffect(() => {
    const float = node.current;
    if (!float || !anchor) return;
    // 顶层渲染：不受外层裁切，也不离开原来的位置，主题变量照样继承。
    float.showPopover?.();
    const settle = () => {
      float.style.maxHeight = "";
      const spot = place(boxOf(anchor), { width: float.offsetWidth, height: float.offsetHeight }, viewSize(), { side, align, least: 80 });
      float.style.left = `${spot.left}px`;
      float.style.top = `${spot.top}px`;
      float.style.maxHeight = `${spot.room}px`;
    };
    settle();
    return followAnchor(float, anchor instanceof Element ? anchor : null, settle);
  }, [node, anchor, side, align]);
}

const swallow = (event: { stopPropagation: () => void }) => event.stopPropagation();

export interface FloatProps {
  anchor: Anchor | null;
  onClose: () => void;
  /** 靠着锚点的哪一边对齐，默认起始边。 */
  align?: Align | undefined;
  role?: "dialog" | "menu" | "listbox";
  label: string;
  className?: string;
  width?: number;
  /** 打开时把焦点放在哪个元素上，默认第一个能停的。 */
  focus?: string;
  children: ReactNode;
}

/** 挂在控件旁的一小块。点外面、按 Escape、焦点走开都会关，关上后焦点回到原处。 */
export function Float({ anchor, onClose, align, role = "dialog", label, className, width, focus, children }: FloatProps) {
  const node = useRef<HTMLDivElement>(null);
  const leaving = useRef(false);
  const close = useLatest(onClose);
  usePlace(node, anchor, { align });

  useLayoutEffect(() => {
    const float = node.current;
    if (!float) return;
    const before = document.activeElement as HTMLElement | null;
    leaving.current = false;
    // 菜单项不占 Tab 位，要指名去找。
    const wanted = focus ?? (role === "menu" ? "[role^='menuitem']:not(:disabled)" : null);
    const first = (wanted ? float.querySelector<HTMLElement>(wanted) : null) ?? firstFocusable(float);
    (first ?? float).focus({ preventScroll: true });
    // Escape 在下面自己接：里面的搜索框、图表要先用它。
    const leave = enterLayer({
      holds: (target) => float.contains(target) || (anchor instanceof Element && anchor.contains(target)),
      onOutside: () => close(),
    });
    return () => {
      leave();
      // 收起时把焦点还回去，这不是使用者走开了，不能再报一次关闭。
      leaving.current = true;
      const now = document.activeElement;
      if ((!now || now === document.body || float.contains(now)) && before?.isConnected) before.focus({ preventScroll: true });
    };
  }, [anchor, close, focus, role]);

  return <div ref={node} popover="manual" role={role} aria-label={label} tabIndex={-1} className={cx("du-data-float", className)} style={{ width }}
    onPointerDown={swallow} onClick={swallow} onDoubleClick={swallow} onContextMenu={swallow}
    onKeyDown={(event) => {
      if (event.key === "Escape" && !isComposing(event)) { event.preventDefault(); close(); }
      event.stopPropagation();
    }}
    onBlur={(event) => {
      const to = event.relatedTarget;
      if (!leaving.current && to && !event.currentTarget.contains(to) && !(anchor instanceof Element && anchor.contains(to))) close();
    }}>{children}</div>;
}

export interface MenuEntry {
  key: string;
  label: string;
  icon?: IconSource | undefined;
  /** 右侧的说明，如快捷键或当前值。 */
  hint?: ReactNode;
  /** 有这个值就是可勾选的一项。 */
  checked?: boolean;
  danger?: boolean;
  disabled?: boolean;
  /** 在它上面隔一条线。 */
  apart?: boolean;
  /** 在它上面写一行小标题。 */
  heading?: string;
  /** 选了之后不收起，用于连续勾选。 */
  stay?: boolean;
  onSelect: () => void;
}

/** 菜单的内容。方向键、Home、End 走动；直接打字跳到那一项，拼音首字母也认。 */
export function MenuItems({ entries, onDone }: { entries: readonly MenuEntry[]; onDone: () => void }) {
  const typed = useTypeahead();
  const roam = useRoving({ selector: "[role^='menuitem']", orientation: "vertical" });
  const typeahead = (event: KeyboardEvent<HTMLElement>) => {
    if (event.key.length !== 1 || event.key === " " || event.ctrlKey || event.metaKey || event.altKey || isComposing(event)) return;
    const items = [...event.currentTarget.querySelectorAll<HTMLElement>("[role^='menuitem']")];
    items[findByPrefix(items, items.indexOf(document.activeElement as HTMLElement), typed(event.key), (item) => item.dataset.text)]?.focus();
  };
  const marked = entries.some((entry) => entry.checked !== undefined);
  return <div className="du-data-menu" role="none" onKeyDown={(event) => { roam(event); typeahead(event); }}>
    {entries.map((entry) => <div key={entry.key} role="none">
      {entry.apart && <div className="du-data-menu-line" role="separator" />}
      {entry.heading && <div className="du-data-menu-heading" role="presentation">{entry.heading}</div>}
      <button type="button" className="du-data-menu-item" data-danger={entry.danger || undefined} data-text={entry.label} disabled={entry.disabled} tabIndex={-1}
        role={entry.checked === undefined ? "menuitem" : "menuitemcheckbox"} aria-checked={entry.checked}
        onPointerMove={(event) => { if (document.activeElement !== event.currentTarget) event.currentTarget.focus({ preventScroll: true }); }}
        onClick={() => { entry.onSelect(); if (!entry.stay) onDone(); }}>
        {marked && <span className="du-data-menu-mark">{entry.checked && <Icon name="check" size={14} />}</span>}
        {entry.icon && <span className="du-data-menu-icon">{renderIcon(entry.icon, 15)}</span>}
        <span className="du-data-menu-label">{entry.label}</span>
        {entry.hint && <span className="du-data-menu-hint">{entry.hint}</span>}
      </button>
    </div>)}
  </div>;
}

export interface MenuFloatProps { anchor: Anchor | null; onClose: () => void; label: string; entries: readonly MenuEntry[]; align?: Align | undefined }

export function MenuFloat({ anchor, onClose, label, entries, align }: MenuFloatProps) {
  return <Float anchor={anchor} onClose={onClose} role="menu" label={label} align={align} className="du-data-float-menu">
    <MenuItems entries={entries} onDone={onClose} />
  </Float>;
}
