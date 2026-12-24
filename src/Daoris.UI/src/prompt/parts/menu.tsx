/* 加号菜单：动作、开关、单选和子菜单放在一处。子菜单在原地换页，窄窗口里也不会伸出去。 */
import { useLayoutEffect, useRef, useState, type KeyboardEvent } from "react";
import { Icon, renderIcon } from "../../foundation/icon.tsx";
import { Shortcut } from "../../foundation/shortcut.tsx";
import { cx, isComposing } from "../../foundation/utils.ts";
import type { ToolEntry } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/menu.css";

export interface EntryMenuProps {
  label: string;
  entries: readonly ToolEntry[];
  onClose: () => void;
}

type Nested = Extract<ToolEntry, { type: "menu" | "choice" }>;
const nested = (entry: ToolEntry | undefined): entry is Nested => entry?.type === "menu" || entry?.type === "choice";

/** 开着几项，含子菜单里的。 */
export function countOn(entries: readonly ToolEntry[]): number {
  return entries.reduce((sum, entry) => sum + (entry.type === "switch" && entry.on ? 1 : entry.type === "menu" ? countOn(entry.entries) : 0), 0);
}

export function EntryMenu({ label, entries, onClose }: EntryMenuProps) {
  const words = usePromptWords();
  const [path, setPath] = useState<readonly string[]>([]);
  const list = useRef<HTMLDivElement>(null);
  const cameFrom = useRef<string>(undefined);
  const moved = useRef(false);

  // 按编号找，外面更新了数据，开着的子菜单跟着更新；那一项没了就停在上一层。
  let here = entries;
  let parent: Nested | undefined;
  for (const id of path) {
    const next = here.find(entry => entry.id === id);
    if (!nested(next)) break;
    parent = next;
    here = next.type === "menu" ? next.entries : [];
  }

  useLayoutEffect(() => {
    if (!moved.current) return;
    moved.current = false;
    const back = cameFrom.current;
    const node = (back ? list.current?.querySelector<HTMLElement>(`[data-id="${CSS.escape(back)}"]`) : undefined)
      ?? list.current?.querySelector<HTMLElement>("[aria-checked='true']") ?? list.current?.querySelector<HTMLElement>("[role^='menuitem']:not([data-back])");
    cameFrom.current = undefined;
    node?.focus({ preventScroll: true });
  }, [path]);

  const enter = (id: string) => { moved.current = true; setPath([...path, id]); };
  const leave = () => { moved.current = true; cameFrom.current = path.at(-1); setPath(path.slice(0, -1)); };
  const keys = (event: KeyboardEvent<HTMLDivElement>) => {
    if (isComposing(event)) return;
    const items = [...event.currentTarget.querySelectorAll<HTMLElement>("[role^='menuitem']")];
    const at = items.indexOf(document.activeElement as HTMLElement);
    const focus = (to: number) => { event.preventDefault(); items[(to + items.length) % items.length]?.focus(); };
    if (event.key === "ArrowDown") focus(at + 1);
    else if (event.key === "ArrowUp") focus(at < 0 ? items.length - 1 : at - 1);
    else if (event.key === "Home") focus(0);
    else if (event.key === "End") focus(items.length - 1);
    else if (event.key === "ArrowLeft" && path.length) { event.preventDefault(); leave(); }
    else if (event.key === "ArrowRight" && items[at]?.getAttribute("aria-haspopup")) { event.preventDefault(); items[at]?.click(); }
    else if (event.key === "Tab") { event.preventDefault(); onClose(); }
    else if (event.key.length === 1 && event.key !== " " && !event.ctrlKey && !event.metaKey && !event.altKey) {
      const key = event.key.toLowerCase();
      const found = [...items.slice(at + 1), ...items.slice(0, at + 1)].find(item => item.dataset.label?.toLowerCase().startsWith(key));
      found?.focus();
    }
  };

  const first = here.find(entry => entry.type !== "line" && entry.type !== "heading")?.id;
  const row = (entry: Exclude<ToolEntry, { type: "line" | "heading" }>) => {
    const off = entry.unavailable;
    const role = entry.type === "switch" ? "menuitemcheckbox" : "menuitem";
    const press = () => {
      if (off) return;
      if (entry.type === "switch") entry.onChange(!entry.on);
      else if (nested(entry)) enter(entry.id);
      else { onClose(); (entry as Extract<ToolEntry, { onSelect: () => void }>).onSelect(); }
    };
    const chosen = entry.type === "choice" ? entry.options.find(option => option.id === entry.value)?.label : undefined;
    const inner = entry.type === "menu" ? entry.badge ?? (countOn(entry.entries) || undefined) : undefined;
    return (
      <button key={entry.id} type="button" role={role} tabIndex={-1} data-id={entry.id} data-label={entry.label} {...(entry.id === first ? { "data-autofocus": "" } : {})} className={cx("du-prompt-menu-item", "danger" in entry && entry.danger && "du-prompt-menu-danger")}
        aria-disabled={off ? true : undefined} {...(entry.type === "switch" ? { "aria-checked": entry.on } : {})} {...(nested(entry) ? { "aria-haspopup": "menu" as const } : {})}
        onPointerMove={event => { if (document.activeElement !== event.currentTarget) event.currentTarget.focus({ preventScroll: true }); }} onClick={press}>
        <span className="du-prompt-menu-icon">{renderIcon(entry.icon, 17)}</span>
        <span className="du-prompt-menu-text"><span>{entry.label}</span>{(off ?? entry.detail) && <small>{off ?? entry.detail}</small>}</span>
        {"shortcut" in entry && entry.shortcut && <Shortcut keys={entry.shortcut} plain />}
        {(chosen ?? inner) !== undefined && <span className="du-prompt-menu-value">{chosen ?? inner}</span>}
        {entry.type === "switch" && <span className="du-prompt-switch" aria-hidden="true" />}
        {nested(entry) && <Icon name="chevronRight" size={14} />}
      </button>
    );
  };

  return (
    <div ref={list} role="menu" aria-label={parent?.label ?? label} className="du-prompt-menu" onKeyDown={keys}>
      {parent && (
        <button type="button" role="menuitem" tabIndex={-1} data-back="" data-label="" className="du-prompt-menu-back" aria-label={words.back} onClick={leave}>
          <Icon name="chevronLeft" size={15} /><span>{parent.label}</span>
        </button>
      )}
      {parent?.type === "choice" ? parent.options.map(option => (
        <button key={option.id} type="button" role="menuitemradio" tabIndex={-1} data-label={option.label} aria-checked={option.id === parent.value} aria-disabled={option.unavailable ? true : undefined} className="du-prompt-menu-item"
          onPointerMove={event => { if (document.activeElement !== event.currentTarget) event.currentTarget.focus({ preventScroll: true }); }}
          onClick={() => { if (option.unavailable) return; parent.onChange(option.id); leave(); }}>
          <span className="du-prompt-menu-icon">{option.id === parent.value && <Icon name="check" size={16} />}</span>
          <span className="du-prompt-menu-text"><span>{option.label}</span>{(option.unavailable ?? option.detail) && <small>{option.unavailable ?? option.detail}</small>}</span>
        </button>
      )) : here.map(entry => entry.type === "line" ? <div key={entry.id} role="separator" className="du-prompt-menu-line" />
        : entry.type === "heading" ? <div key={entry.id} role="presentation" className="du-prompt-menu-heading">{entry.label}</div>
        : row(entry as Exclude<ToolEntry, { type: "line" | "heading" }>))}
    </div>
  );
}
