import { useMergedRef } from "../../foundation/hooks.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { useEffect, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { drawIcon } from "../core/icon";
import { strokeOf, strokeText, type Stroke } from "../core/keys";
import { useLabels, useSize } from "../core/labels";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { describeShortcut, Shortcut } from "../../foundation/Shortcut.tsx";
import { State } from "../core/Parts";
import { cx, useEvent, type Size } from "../core/react";
import { find } from "../core/search";
import { Dialog } from "../overlay/Dialog";
import { useCommandRegistry, useCommandSnapshot } from "./Commands";
import "../core/tokens.css";
import { Highlight } from "../../foundation/Text.tsx";
import "./command.css";

export interface ShortcutRecorderProps extends RootProps {
  label: string;
  /** Told once the keys have been let rest: a second stroke may follow the first. */
  onRecord: (keys: string) => void;
  onClear?: () => void;
  onCancel: () => void;
}

/** Takes the next keys pressed as a shortcut. While it listens nothing else in the window hears them. */
export function ShortcutRecorder({ label, onRecord, onClear, onCancel, className, style, ref }: ShortcutRecorderProps) {
  const labels = useLabels(), node = useRef<HTMLDivElement>(null), [strokes, setStrokes] = useState<Stroke[]>([]), [wrong, setWrong] = useState(false);
  const outer = useMergedRef(node, ref);
  const text = strokes.map(stroke => strokeText(stroke)).join(" "), finish = useEvent(() => { if (text) onRecord(text); });
  useEffect(() => node.current?.focus({ preventScroll: true }), []);
  useEffect(() => {
    if (!strokes.length) return;
    const later = setTimeout(finish, strokes.length > 1 ? 120 : 800);
    return () => clearTimeout(later);
  }, [strokes, finish]);
  const press = (event: KeyboardEvent) => {
    event.preventDefault();
    event.stopPropagation();
    const plain = !event.ctrlKey && !event.metaKey && !event.altKey && !event.shiftKey;
    if (plain && event.key === "Escape") { onCancel(); return; }
    if (plain && event.key === "Backspace" && !strokes.length) { onClear?.(); return; }
    if (plain && event.key === "Enter" && strokes.length) { finish(); return; }
    const made = event.repeat ? null : strokeOf({ ...pickKeys(event), code: event.code });
    if (!made) return;
    // A letter alone would be taken from everyone who types.
    if (!strokes.length && !made.ctrl && !made.meta && !made.alt && !/^f\d+$/.test(made.key)) { setWrong(true); return; }
    setWrong(false);
    setStrokes([...strokes, made].slice(0, 2));
  };
  return <div style={style} ref={outer} tabIndex={0} role="textbox" aria-readonly="true" aria-label={label} aria-invalid={wrong || undefined} className={cx("du-navigation-scope du-navigation-recorder", className)} onKeyDown={press} onBlur={() => { if (text) finish(); else onCancel(); }}>
    {text ? <Shortcut keys={text} /> : <span>{wrong ? labels.recordInvalid : labels.record}</span>}
  </div>;
}
const pickKeys = ({ key, ctrlKey, metaKey, altKey, shiftKey }: KeyboardEvent) => ({ key, ctrlKey, metaKey, altKey, shiftKey });

export interface ShortcutListProps extends RootProps {
  size?: Size;
  /** Only shows them. */
  readOnly?: boolean;
}

/** A shortcut in words, as its caps are drawn. */
const written = (keys: string, between: string, then: string) =>
  keys.trim().split(/\s+/).map(stroke => describeShortcut(stroke).map(key => key.shown).join(between)).join(then);

/** Every command with its keys, to look one up by name or by keys and to choose others. */
export function ShortcutList({ size, className, readOnly, style, ref }: ShortcutListProps) {
  const labels = useLabels(), own = useSize(size), registry = useCommandRegistry(), { commands, bindings } = useCommandSnapshot();
  const [query, setQuery] = useState(""), [writing, setWriting] = useState<string | null>(null), [clash, setClash] = useState<{ id: string; keys: string; other: string; otherId: string } | null>(null);
  const groups = useMemo(() => {
    const by = new Map<string, { command: (typeof commands)[number]; keys: readonly string[]; ranges: readonly (readonly [number, number])[] }[]>(), plain = query.trim().toLowerCase().replace(/\s*\+\s*/g, "+");
    for (const command of commands) {
      if (command.hidden) continue;
      const keys = bindings[command.id] ?? registry.keysOf(command.id), name = find(query, command.title);
      const byKeys = !!plain && keys.some(key => written(key, "+", " ").toLowerCase().includes(plain) || key.toLowerCase().includes(plain));
      if (query.trim() && !name && !byKeys) continue;
      const group = command.group ?? labels.other;
      by.set(group, [...by.get(group) ?? [], { command, keys, ranges: name?.ranges ?? [] }]);
    }
    return [...by];
  }, [commands, bindings, query, registry, labels]);
  const back = useRef<HTMLElement | null>(null);
  const done = () => { setWriting(null); requestAnimationFrame(() => back.current?.focus({ preventScroll: true })); };
  const record = (id: string, keys: string) => {
    const other = registry.clash(id, keys);
    // Nothing is taken from another command without a word.
    if (other) setClash({ id, keys, other: other.title, otherId: other.id }); else { registry.bind(id, [keys]); setClash(null); }
    done();
  };
  return <div style={style} ref={ref} className={cx("du-navigation-scope du-navigation-keys", className)} data-size={own}>
    <div className="du-navigation-keys-head">
      <SearchField size="sm" value={query} label={labels.shortcutsSearch} onChange={setQuery} />
      {!readOnly && <Button size="sm" variant="ghost" aria-disabled={!Object.keys(bindings).length || undefined} onClick={() => { registry.resetBindings(); setClash(null); }}>{labels.resetAll}</Button>}
    </div>
    {!groups.length && <State kind="empty" title={query ? labels.noResult(query) : undefined} />}
    {groups.map(([group, rows]) => <section key={group} className="du-navigation-keys-group"><h3 className="du-navigation-keys-title">{group}</h3><ul className="du-navigation-keys-list">
      {rows.map(({ command, keys, ranges }) => <li key={command.id} className="du-navigation-keys-row">
        <span className="du-navigation-keys-name">{command.icon && <span className="du-navigation-keys-icon">{drawIcon(command.icon)}</span>}<Highlight ranges={ranges}>{command.title}</Highlight></span>
        {bindings[command.id] && !readOnly && writing !== command.id && <IconButton size="xs" className="du-navigation-keys-reset" icon="undo" label={`${labels.resetOne}：${command.title}`} hint={labels.resetOne} onClick={() => { registry.bind(command.id, null); setClash(null); }} />}
        {writing === command.id ? <ShortcutRecorder label={`${labels.record}：${command.title}`} onRecord={next => record(command.id, next)} onClear={() => { registry.bind(command.id, []); done(); }} onCancel={done} />
          : readOnly ? <span className="du-navigation-keys-value">{keys.map(key => <Shortcut key={key} keys={key} />)}</span>
            : <button type="button" className="du-navigation-keys-value" title={labels.recordHint} aria-label={`${command.title}：${keys.length ? keys.map(key => written(key, " ", ` ${labels.then} `)).join("，") : labels.unbound}`}
                onClick={event => { back.current = event.currentTarget; setClash(null); setWriting(command.id); }} onFocus={event => { if (writing === null) back.current = event.currentTarget; }}>
                {keys.length ? keys.map(key => <Shortcut key={key} keys={key} />) : <span className="du-navigation-keys-none">{labels.unbound}</span>}</button>}
        {clash?.id === command.id && <div className="du-navigation-keys-clash" role="alert"><Icon name="warning" /><Shortcut keys={clash.keys} /><span className="du-navigation-keys-told">{labels.conflict(clash.other)}</span>
          <Button size="sm" onClick={() => { registry.bind(clash.otherId, registry.keysOf(clash.otherId).filter(theirs => registry.clash(clash.otherId, theirs)?.id !== command.id && theirs !== clash.keys)); registry.bind(command.id, [clash.keys]); setClash(null); }}>{labels.takeOver}</Button>
          <Button size="sm" variant="ghost" onClick={() => setClash(null)}>{labels.cancel}</Button></div>}
      </li>)}
    </ul></section>)}
  </div>;
}

export function ShortcutDialog({ open, onOpenChange, readOnly, size }: { open: boolean; onOpenChange: (open: boolean) => void; readOnly?: boolean; size?: Size }) {
  return <Dialog open={open} onOpenChange={onOpenChange} title={useLabels().shortcuts} width="md" size={size} flush><ShortcutList readOnly={readOnly} size={size} /></Dialog>;
}
