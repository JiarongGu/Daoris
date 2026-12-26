import { useMergedRef } from "../../foundation/hooks.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type MouseEvent, type ReactNode } from "react";
import { useAct } from "../core/act.ts";
import { Button, CopyButton, cx, Icon, IconButton, useControlled } from "../core/foundation.ts";
import { useArtifactWords } from "../words.tsx";
import "./source.css";
import { Empty } from "../../foundation/Empty.tsx";
import "../browser/browser.css";

export interface SourceFile {
  /** 路径，也是它的标识。 */
  path: string;
  text: string;
  language?: string;
  /** 这一版里它变没变。 */
  change?: "added" | "changed" | "removed";
}

export interface LineRange { start: number; end: number }

export interface SourceRenderContext {
  wrap: boolean;
  /** 应用的代码组件支持行选择时，把选中的范围报回来。 */
  onSelectLines: (range: LineRange | undefined) => void;
  selected: LineRange | undefined;
}

export interface SourcePaneProps extends RootProps {
  files: readonly SourceFile[];
  path?: string | undefined;
  defaultPath?: string | undefined;
  onPathChange?: ((path: string) => void) | undefined;
  /** 用自己的代码组件来画，例如带高亮的查看器。不给就是带行号的纯文本。 */
  render?: ((file: SourceFile, context: SourceRenderContext) => ReactNode) | undefined;
  selected?: LineRange | undefined;
  /** 选中了几行，可以拿去请求修改。 */
  onSelectedChange?: ((file: SourceFile, range: LineRange | undefined) => void) | undefined;
  /** 给了它就能直接改源代码；保存通常会产生新版本。 */
  onSave?: ((file: SourceFile, text: string) => unknown) | undefined;
  /** 有没保存的改动时告诉外面，好在离开前提醒。 */
  onDirtyChange?: ((dirty: boolean) => void) | undefined;
  /** 选区旁边的动作，例如“请求修改这几行”。 */
  selectionActions?: ((file: SourceFile, range: LineRange) => ReactNode) | undefined;
}

/** 源代码。一个文件时没有文件栏；可以按行选、复制、换行显示，也可以直接改。 */
export function SourcePane({ files, path, defaultPath, onPathChange, render, selected: selection, onSelectedChange, onSave, onDirtyChange, selectionActions, className, style, ref }: SourcePaneProps) {
  const t = useArtifactWords();
  const [current, setPath] = useControlled(path, defaultPath ?? files[0]?.path ?? "", onPathChange);
  const file = files.find((item) => item.path === current) ?? files[0];
  const [wrap, setWrap] = useState(false);
  const [own, setOwn] = useState<LineRange>();
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const [editing, setEditing] = useState(false);
  const selected = onSelectedChange && selection !== undefined ? selection : own;
  const save = useAct(onSave);
  const draft = file ? drafts[file.path] : undefined;
  const dirty = Boolean(file && draft !== undefined && draft !== file.text);
  const dirtyAnywhere = files.some((item) => drafts[item.path] !== undefined && drafts[item.path] !== item.text);
  const report = useRef(onDirtyChange);
  useEffect(() => { report.current = onDirtyChange; });
  useEffect(() => { report.current?.(dirtyAnywhere); }, [dirtyAnywhere]);

  if (!file) return <Empty ref={ref} style={style} fill icon="code" title={t.source.empty} description={<p>{t.source.emptyText}</p>} />;

  const select = (range: LineRange | undefined) => { setOwn(range); onSelectedChange?.(file, range); };
  const drop = () => { setDrafts((old) => { const next = { ...old }; delete next[file.path]; return next; }); save.clear(); };
  const keep = async () => { if (draft !== undefined && await save.run(file, draft)) { drop(); setEditing(false); } };

  return (
    <div ref={ref} style={style} className={cx("du-artifacts-source", className)}>
      <header>
        {files.length > 1 ? (
          <nav aria-label={t.source.files}>
            {files.map((item) => (
              <button key={item.path} type="button" aria-current={item === file ? "true" : undefined} title={item.path} data-change={item.change} onClick={() => { setPath(item.path); select(undefined); }}>
                {item.path.split("/").at(-1)}
                {drafts[item.path] !== undefined && drafts[item.path] !== item.text && <i aria-label={t.source.unsaved} />}
              </button>
            ))}
          </nav>
        ) : <span className="du-artifacts-source-name">{file.path}{file.language && <small>{file.language}</small>}</span>}
        <div className="du-artifacts-source-tools">
          {!editing && <IconButton icon="text" label={t.source.wrap} pressed={wrap} size="sm" onClick={() => setWrap(!wrap)} />}
          {onSave && <IconButton icon="edit" label={editing ? t.source.view : t.source.edit} pressed={editing} size="sm" onClick={() => { setEditing(!editing); select(undefined); }} />}
          <CopyButton value={draft ?? file.text} label={t.source.copyFile} />
        </div>
      </header>
      <div className="du-artifacts-source-body">
        {editing && onSave
          ? <SourceEditor value={draft ?? file.text} label={file.path} onChange={(text) => setDrafts((old) => ({ ...old, [file.path]: text }))} onSave={() => void keep()} />
          : render?.({ ...file, text: draft ?? file.text }, { wrap, onSelectLines: select, selected }) ?? <PlainSource text={draft ?? file.text} label={file.path} wrap={wrap} selected={selected} onSelect={select} />}
      </div>
      {selected && !editing && (
        <footer className="du-artifacts-source-bar">
          <span>{t.source.lines(selected.start, selected.end)}</span>
          <CopyButton value={file.text.split("\n").slice(selected.start - 1, selected.end).join("\n")} variant="ghost">{t.source.copyLines}</CopyButton>
          {selectionActions?.(file, selected)}
          <IconButton icon="close" label={t.source.clearLines} size="xs" onClick={() => select(undefined)} />
        </footer>
      )}
      {(dirty || save.error) && (
        <footer className="du-artifacts-source-bar" data-tone={save.error ? "danger" : undefined}>
          <span role={save.error ? "alert" : "status"}>{save.error ?? t.source.unsaved}</span>
          <Button size="sm" variant="ghost" disabled={save.busy} onClick={drop}>{t.source.discard}</Button>
          <Button size="sm" variant="solid" shortcut="mod+s" busy={save.busy} onClick={() => void keep()}>{t.source.save}</Button>
        </footer>
      )}
    </div>
  );
}

export interface PlainSourceProps extends RootProps {
  text: string;
  label: string;
  wrap?: boolean | undefined;
  selected?: LineRange | undefined;
  onSelect?: ((range: LineRange | undefined) => void) | undefined;
}

/** 带行号的纯文本。点行号选一行，拖动或按住 Shift 再点选一段；键盘用方向键与 Shift。 */
export function PlainSource({ text, label, wrap, selected, onSelect, className, style, ref }: PlainSourceProps) {
  const t = useArtifactWords();
  const lines = useMemo(() => text.split("\n"), [text]);
  const anchor = useRef<number>(undefined);
  const box = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(box, ref);
  const [dragging, setDragging] = useState(false);
  const [at, setAt] = useState(1);
  const range = (from: number, to: number): LineRange => ({ start: Math.min(from, to), end: Math.max(from, to) });
  const lineOf = (event: { target: EventTarget }) => Number((event.target as HTMLElement).closest<HTMLElement>("[data-line]")?.dataset.line ?? 0);
  useEffect(() => {
    if (!dragging) return;
    const stop = () => setDragging(false);
    window.addEventListener("pointerup", stop);
    window.addEventListener("pointercancel", stop);
    return () => { window.removeEventListener("pointerup", stop); window.removeEventListener("pointercancel", stop); };
  }, [dragging]);

  const press = (event: MouseEvent, line: number) => {
    if (!onSelect || event.button !== 0) return;
    event.preventDefault();
    (event.currentTarget as HTMLElement).focus({ preventScroll: true });
    setAt(line);
    if (event.shiftKey && anchor.current) { onSelect(range(anchor.current, line)); return; }
    anchor.current = line;
    setDragging(true);
    onSelect(selected && selected.start === line && selected.end === line ? undefined : { start: line, end: line });
  };
  const keyed = (event: KeyboardEvent) => {
    if (!onSelect || !(event.target as HTMLElement).matches("button")) return;
    const to = event.key === "ArrowDown" ? at + 1 : event.key === "ArrowUp" ? at - 1 : event.key === "Home" ? 1 : event.key === "End" ? lines.length : 0;
    if (event.key === "Escape" && selected) { event.preventDefault(); event.stopPropagation(); onSelect(undefined); return; }
    if (event.key === "Enter" || event.key === " ") { event.preventDefault(); anchor.current = at; onSelect({ start: at, end: at }); return; }
    if (!to) return;
    event.preventDefault();
    const next = Math.max(1, Math.min(lines.length, to));
    setAt(next);
    box.current?.querySelector<HTMLElement>(`[data-line="${next}"] > button`)?.focus();
    if (event.shiftKey) { anchor.current ??= at; onSelect(range(anchor.current, next)); }
  };

  return (
    <div ref={outer} role="group" aria-label={label} className={cx("du-artifacts-plain", className)} data-wrap={wrap || undefined} data-dragging={dragging || undefined} style={{ "--_digits": String(lines.length).length, ...style } as CSSProperties}
      onKeyDown={keyed} onPointerOver={(event) => { const line = lineOf(event); if (dragging && line && anchor.current) onSelect?.(range(anchor.current, line)); }}>
      {lines.map((line, index) => {
        const number = index + 1;
        const on = selected !== undefined && number >= selected.start && number <= selected.end;
        return (
          <div key={index} data-line={number} data-on={on || undefined}>
            {onSelect
              ? <button type="button" tabIndex={number === Math.min(at, lines.length) ? 0 : -1} aria-label={t.source.line(number)} aria-pressed={on} onMouseDown={(event) => press(event, number)}>{number}</button>
              : <span aria-hidden="true">{number}</span>}
            <code>{line || "\n"}</code>
          </div>
        );
      })}
    </div>
  );
}

function SourceEditor({ value, label, onChange, onSave }: { value: string; label: string; onChange: (text: string) => void; onSave: () => void }) {
  const t = useArtifactWords();
  const [escaped, setEscaped] = useState(false);
  return (
    <>
      <textarea className="du-artifacts-source-editor" aria-label={label} value={value} spellCheck={false} autoCapitalize="off" autoCorrect="off" autoFocus
        onChange={(event) => onChange(event.target.value)}
        onKeyDown={(event) => {
          if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "s") { event.preventDefault(); onSave(); return; }
          // 按过 Esc 之后 Tab 用来离开，键盘不会困在里面。
          if (event.key === "Escape") { event.stopPropagation(); setEscaped(true); return; }
          if (event.key === "Tab" && !escaped && !event.shiftKey) {
            event.preventDefault();
            const node = event.currentTarget;
            // 走浏览器自己的插入，撤销记录才不会断。
            if (!document.execCommand("insertText", false, "  ")) { node.setRangeText("  ", node.selectionStart, node.selectionEnd, "end"); onChange(node.value); }
            return;
          }
          if (event.key !== "Shift") setEscaped(false);
        }} />
      <span className="du-foundation-hidden" role="note"><Icon name="info" size="xs" />{t.source.tabHint}</span>
    </>
  );
}
