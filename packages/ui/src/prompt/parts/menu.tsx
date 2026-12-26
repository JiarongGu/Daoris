/* 加号菜单：动作、开关、单选和子菜单放在一处。子菜单在原地换页，窄窗口里也不会伸出去。 */
import { useMergedRef } from "../../foundation/hooks.ts";
import { useLayoutEffect, useRef, useState, type KeyboardEvent } from "react";
import { useMenuKeys } from "../../foundation/float.ts";
import { Icon, renderIcon } from "../../foundation/icon.tsx";
import { Shortcut } from "../../foundation/shortcut.tsx";
import { cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import type { ToolEntry } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/controls.css";
import "../styles/menu.css";

export interface EntryMenuProps extends RootProps {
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

export function EntryMenu({ label, entries, onClose, className, style, ref }: EntryMenuProps) {
  const words = usePromptWords();
  const [path, setPath] = useState<readonly string[]>([]);
  const list = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(list, ref);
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
  const walk = useMenuKeys({ onClose });
  const keys = (event: KeyboardEvent<HTMLDivElement>) => {
    if (isComposing(event)) return;
    const on = (event.target as HTMLElement).closest<HTMLElement>("[role^='menuitem']");
    if (event.key === "ArrowLeft" && path.length) { event.preventDefault(); leave(); }
    else if (event.key === "ArrowRight" && on?.getAttribute("aria-haspopup")) { event.preventDefault(); on.click(); }
    else walk(event);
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
        <span className="du-prompt-menu-icon">{renderIcon(entry.icon, "md")}</span>
        <span className="du-prompt-menu-text"><span>{entry.label}</span>{(off ?? entry.description) && <small>{off ?? entry.description}</small>}</span>
        {"shortcut" in entry && entry.shortcut && <Shortcut keys={entry.shortcut} plain />}
        {(chosen ?? inner) !== undefined && <span className="du-prompt-menu-value">{chosen ?? inner}</span>}
        {entry.type === "switch" && <span className="du-prompt-switch" aria-hidden="true" />}
        {nested(entry) && <Icon name="chevronRight" size="sm" />}
      </button>
    );
  };

  return (
    <div style={style} ref={outer} role="menu" aria-label={parent?.label ?? label} className={cx("du-prompt-menu", className)} onKeyDown={keys}>
      {parent && (
        <button type="button" role="menuitem" tabIndex={-1} data-back="" data-label="" className="du-prompt-menu-back" aria-label={words.back} onClick={leave}>
          <Icon name="chevronLeft" size="md" /><span>{parent.label}</span>
        </button>
      )}
      {parent?.type === "choice" ? parent.options.map(option => (
        <button key={option.id} type="button" role="menuitemradio" tabIndex={-1} data-label={option.label} aria-checked={option.id === parent.value} aria-disabled={option.unavailable ? true : undefined} className="du-prompt-menu-item"
          onPointerMove={event => { if (document.activeElement !== event.currentTarget) event.currentTarget.focus({ preventScroll: true }); }}
          onClick={() => { if (option.unavailable) return; parent.onChange(option.id); leave(); }}>
          <span className="du-prompt-menu-icon">{option.id === parent.value && <Icon name="check" size="md" />}</span>
          <span className="du-prompt-menu-text"><span>{option.label}</span>{(option.unavailable ?? option.description) && <small>{option.unavailable ?? option.description}</small>}</span>
        </button>
      )) : here.map(entry => entry.type === "line" ? <div key={entry.id} role="separator" className="du-prompt-menu-line" />
        : entry.type === "heading" ? <div key={entry.id} role="presentation" className="du-prompt-menu-heading">{entry.label}</div>
        : row(entry as Exclude<ToolEntry, { type: "line" | "heading" }>))}
    </div>
  );
}
