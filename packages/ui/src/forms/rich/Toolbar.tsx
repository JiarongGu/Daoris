import { useRef, useState, useSyncExternalStore } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import { Shortcut } from "../../foundation/Shortcut.tsx";
import { IconButton } from "../../foundation/Button.tsx";
import { cx, isMac } from "../core/base.ts";
import { Icon, type FormIconName } from "../core/icons.tsx";
import { useWords } from "../core/words.tsx";
import { Select } from "../select/Select.tsx";
import { edges, isCaret } from "./model.ts";
import type { BlockType, MarkName } from "./model.ts";
import type { RichStore } from "./store.ts";
import "../styles/base.css";
import "../styles/field.css";
import "../styles/rich.css";

export interface ToolProps {
  label: string;
  icon: FormIconName;
  keys?: string;
  pressed?: boolean;
  disabled?: boolean;
  onClick: () => void;
}

/** 工具栏上的一个键。按下不抢正文的焦点；不能用时仍留在方向键的次序里。 */
export function Tool({ label, icon, keys, pressed, disabled, onClick }: ToolProps) {
  return (
    <IconButton size="sm" tone={pressed ? "accent" : undefined} icon={<Icon name={icon} />} label={label} shortcut={keys} pressed={pressed} aria-disabled={disabled || undefined}
      onMouseDown={(event) => event.preventDefault()} onClick={onClick} />
  );
}

/** 方向键在一排键之间走，整排只占一个 Tab 位。Esc 回到正文。 */
export function ToolRow({ label, onLeave, className, children }: { label: string; onLeave?: () => void; className?: string; children: ReactNode }) {
  const box = useRef<HTMLDivElement>(null);
  const [here, setHere] = useState<Element | null>(null);
  const stops = () => [...(box.current?.querySelectorAll<HTMLElement>("button, input, [tabindex]") ?? [])].filter((node) => !node.closest("[popover]") && !node.classList.contains("du-forms-clear"));
  const settle = (node: HTMLDivElement | null) => {
    box.current = node;
    const list = stops();
    const current = here && list.includes(here as HTMLElement) ? here : list[0];
    for (const one of list) one.tabIndex = one === current ? 0 : -1;
  };
  const onKeyDown = (event: KeyboardEvent) => {
    if ((event.target as HTMLElement).closest("[popover]") !== box.current?.closest("[popover]")) return;
    if (event.key === "Escape" && onLeave) {
      event.preventDefault();
      event.stopPropagation();
      return onLeave();
    }
    const list = stops();
    const at = list.indexOf(document.activeElement as HTMLElement);
    const to = event.key === "ArrowRight" ? at + 1 : event.key === "ArrowLeft" ? at - 1 : event.key === "Home" ? 0 : event.key === "End" ? list.length - 1 : null;
    if (to === null) return;
    event.preventDefault();
    list[(to + list.length) % list.length]?.focus();
  };
  return (
    <div
      ref={settle}
      role="toolbar"
      aria-label={label}
      className={cx("du-forms-tools", className)}
      onKeyDown={onKeyDown}
      onFocus={(event) => {
        if (stops().includes(event.target)) setHere(event.target);
      }}
    >
      {children}
    </div>
  );
}

const marks: [MarkName, "bold" | "italic" | "underline" | "strike" | "code", FormIconName, string][] = [
  ["bold", "bold", "bold", "Mod+B"],
  ["italic", "italic", "italic", "Mod+I"],
  ["underline", "underline", "underline", "Mod+U"],
  ["strike", "strike", "strike", "Mod+Shift+X"],
  ["code", "code", "code", "Mod+E"],
];

export function MarkTools({ store, onLink, plain }: { store: RichStore; onLink?: () => void; plain?: boolean }) {
  const words = useWords();
  const { doc, span } = useSyncExternalStore(store.subscribe, store.snapshot);
  const active = store.marks();
  const code = doc[edges(span)[0].block]?.type === "code" && doc[edges(span)[1].block]?.type === "code";
  return (
    <>
      {marks.filter(([mark]) => !plain || mark !== "underline").map(([mark, label, icon, keys]) => (
        <Tool key={mark} icon={icon} label={words[label]} keys={keys} pressed={!code && active.includes(mark)} disabled={code || store.readOnly} onClick={() => store.toggle(mark)} />
      ))}
      {onLink ? (
        <Tool icon="link" label={words.link} keys="Mod+K" pressed={store.linkHere() !== null} disabled={code || store.readOnly} onClick={onLink} />
      ) : null}
    </>
  );
}

const blocks: [BlockType, "paragraph" | "heading1" | "heading2" | "heading3" | "bulleted" | "numbered" | "todo" | "quote" | "codeBlock", FormIconName, string][] = [
  ["paragraph", "paragraph", "text", "Mod+Alt+0"],
  ["heading1", "heading1", "heading1", "Mod+Alt+1"],
  ["heading2", "heading2", "heading2", "Mod+Alt+2"],
  ["heading3", "heading3", "heading3", "Mod+Alt+3"],
  ["bullet", "bulleted", "list", "Mod+Shift+8"],
  ["number", "numbered", "numbers", "Mod+Shift+7"],
  ["todo", "todo", "checklist", "Mod+Shift+9"],
  ["quote", "quote", "quote", "Mod+Shift+."],
  ["code", "codeBlock", "codeBlock", "Mod+Alt+C"],
];

export interface RichToolbarProps {
  store: RichStore;
  onLink?: () => void;
  /** 只留常用的几个：撰写框里地方小 */
  compact?: boolean;
  className?: string;
  /** 右侧附加的按钮 */
  children?: ReactNode;
}

/** 正文上方的格式栏。也可以拿去放在别的位置，只要给它同一个 store。 */
export function RichToolbar({ store, onLink, compact, className, children }: RichToolbarProps) {
  const words = useWords();
  const state = useSyncExternalStore(store.subscribe, store.snapshot);
  const type = store.blockType();
  const direct = blocks.slice(4);
  return (
    <ToolRow label={words.toolbar} onLeave={() => store.takeFocus?.()} className={className}>
      {compact ? null : (
        <>
          <Tool icon="undo" label={words.undo} keys="Mod+Z" disabled={!state.canUndo} onClick={() => store.undo()} />
          <Tool icon="redo" label={words.redo} keys={isMac ? "Mod+Shift+Z" : "Mod+Y"} disabled={!state.canRedo} onClick={() => store.redo()} />
          <i className="du-forms-tools-line" />
          <Select<BlockType>
            aria-label={words.blockType}
            variant="quiet"
            size="sm"
            listWidth={220}
            searchable={false}
            disabled={store.readOnly}
            placeholder={words.blockType}
            value={type}
            options={blocks.map(([value, label, icon, keys]) => ({ value, label: words[label], icon: <Icon name={icon} />, end: <Shortcut keys={keys} /> }))}
            onChange={(next) => {
              if (next && next !== store.blockType()) store.setType(next);
              requestAnimationFrame(() => store.takeFocus?.());
            }}
            className="du-forms-block-choice"
          />
          <i className="du-forms-tools-line" />
        </>
      )}
      <MarkTools store={store} onLink={onLink} plain={compact} />
      <i className="du-forms-tools-line" />
      {direct.map(([value, label, icon, keys]) => (
        <Tool key={value} icon={icon} label={words[label]} keys={keys} pressed={type === value} disabled={store.readOnly} onClick={() => store.setType(value)} />
      ))}
      {compact ? null : <Tool icon="rule" label={words.divider} disabled={store.readOnly || !isCaret(state.span)} onClick={() => store.divider()} />}
      {children ? <span className="du-forms-tools-end">{children}</span> : null}
    </ToolRow>
  );
}
