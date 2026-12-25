import { useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { reasonOf } from "../../foundation/utils.ts";
import { drawIcon } from "../core/icon";
import { composing } from "../core/keys";
import { useLabels, useSize } from "../core/labels";
import { IconButton } from "../../foundation/button.tsx";
import { Shortcut } from "../../foundation/shortcut.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { Announce, State } from "../core/parts";
import { loopTab, Portal, useLayer, usePresence } from "../core/layers";
import { cx, useControlled, useEvent, type Size } from "../core/react";
import { useCommandRegistry, useCommands, useCommandSnapshot } from "./Commands";
import { ranked, type Hit } from "./rank";
import type { Command } from "./registry";
import "../core/tokens.css";
import "./command.css";
import { Highlight } from "../../foundation/text.tsx";
import "../overlay/dialog.css";

/** Something else the palette looks through: conversations, files, people. */
export interface PaletteSource {
  id: string;
  label: string;
  /** Typed first, only this is looked through: "@" for people. ">" keeps to the commands. */
  prefix?: string;
  search: (query: string, signal: AbortSignal) => readonly Command[] | Promise<readonly Command[]>;
  /** Asked with nothing typed as well. */
  always?: boolean;
  /** How long typing has to rest before it is asked. */
  delay?: number;
}

export interface CommandPaletteProps {
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean) => void;
  /** The keys it opens and closes with. An empty text leaves it without. */
  shortcut?: string;
  placeholder?: string;
  sources?: readonly PaletteSource[];
  /** Offered when nothing was found, with what was typed. */
  fallback?: (query: string) => Command | null;
  /** At the start of the foot, in place of the hints. */
  footer?: ReactNode;
  size?: Size;
  className?: string;
}

interface Got { query: string; items: readonly Command[]; busy: boolean; problem: string | null }
interface Group { id: string; label: string; hits: Hit[]; busy?: boolean; problem?: string | null }

/**
 * Everything that can be done and everything that can be found, from one field. A command with more to choose opens a page of its own, and
 * Backspace in an empty field goes back.
 */
export function CommandPalette({ open: held, defaultOpen = false, onOpenChange, shortcut = "Mod+K", placeholder, sources = [], fallback, footer, size, className }: CommandPaletteProps) {
  const labels = useLabels(), registry = useCommandRegistry(), own = useSize(size), scene = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useControlled(held, defaultOpen, onOpenChange), present = usePresence(open, scene);
  useCommands(useMemo<Command[]>(() => shortcut ? [{ id: "du.palette", title: labels.palette, shortcut, hidden: true, overDialogs: open, run: () => setOpen(!open) }] : [], [shortcut, labels, open, setOpen]));
  if (!present) return null;
  return <Portal open={open}>
    <div ref={scene} className="du-navigation-ground du-navigation-palette-ground" data-state={open ? "open" : "closed"} onPointerDown={event => { if (event.target === event.currentTarget) setOpen(false); }}>
      <Panel open={open} close={() => setOpen(false)} registry={registry} placeholder={placeholder} sources={sources} fallback={fallback} footer={footer} size={own} className={className} />
    </div>
  </Portal>;
}

function Panel({ open, close, registry, placeholder, sources, fallback, footer, size, className }: {
  open: boolean; close: () => void; registry: ReturnType<typeof useCommandRegistry>; placeholder?: string; sources: readonly PaletteSource[]; fallback?: CommandPaletteProps["fallback"]; footer?: ReactNode; size: Size; className?: string;
}) {
  const labels = useLabels(), id = useId(), panel = useRef<HTMLDivElement>(null), field = useRef<HTMLInputElement>(null), list = useRef<HTMLDivElement>(null);
  const [text, setText] = useState(""), [pages, setPages] = useState<Command[]>([]), [at, setAt] = useState<string | null>(null), [got, setGot] = useState<Readonly<Record<string, Got>>>({}), [again, setAgain] = useState(0);
  const { commands, recent, running } = useCommandSnapshot(), page = pages.at(-1), pointer = useRef({ x: -1, y: -1 }), path = pages.map(page => page.id).join("\n");
  const { wrap } = useLayer({ open, panel, modal: true, outside: false, focus: () => field.current, onDismiss: () => { if (text) { setText(""); setAt(null); } else close(); } });

  // Which places are looked in for what was typed.
  const typed = text.trimStart(), one = page ? undefined : sources.find(source => source.prefix && typed.startsWith(source.prefix)), only = !page && typed.startsWith(">");
  const query = (one ? typed.slice(one.prefix!.length) : only ? typed.slice(1) : typed).trim();
  const live = useMemo<PaletteSource[]>(() => {
    if (page) return typeof page.children === "function" ? [{ id: page.id, label: page.title, search: page.children, always: true, delay: 120 }] : [];
    return only ? [] : one ? [{ ...one, always: true }] : sources.filter(source => source.always || query);
  }, [page, only, one, sources, !!query]);

  const names = live.map(source => source.id).join("\n");
  const ask = useEvent((signal: AbortSignal) => {
    for (const source of live) {
      if (!query && !source.always) continue;
      const put = (next: Partial<Got>) => { if (!signal.aborted) setGot(before => ({ ...before, [source.id]: { ...(before[source.id] ?? { query, items: [], problem: null }), ...next, busy: next.busy ?? false } })); };
      const go = () => {
        if (signal.aborted) return;
        try {
          const found = source.search(query, signal);
          if (!(found instanceof Promise)) { put({ items: found, query, problem: null }); return; }
          put({ busy: true });
          found.then(items => put({ items, query, problem: null }), (error: unknown) => put({ items: [], problem: reasonOf(error, labels.failed) }));
        } catch (error) { put({ items: [], problem: reasonOf(error, labels.failed) }); }
      };
      if (source.delay === 0 || !query) go(); else { put({ busy: true }); setTimeout(go, source.delay ?? 120); }
    }
  });
  useEffect(() => { const stop = new AbortController(); ask(stop.signal); return () => stop.abort(); }, [query, names, path, again, ask]);

  const groups = useMemo<Group[]>(() => {
    const listed = commands.filter(command => !command.hidden && (command.run || command.children)), out: Group[] = [];
    const grouped = (all: readonly Command[], base: string) => {
      const by = new Map<string, Hit[]>();
      for (const hit of ranked(query, all)) { const name = hit.command.group ?? base; by.set(name, [...by.get(name) ?? [], hit]); }
      for (const [name, hits] of by) out.push({ id: "c:" + name, label: name, hits });
    };
    if (page) { if (typeof page.children !== "function") grouped(page.children ?? [], ""); }
    else if (!one) {
      if (!query) {
        const last = recent.map(key => listed.find(command => command.id === key)).filter(command => command !== undefined);
        if (last.length) out.push({ id: "recent", label: labels.recent, hits: last.map(command => ({ command, score: 0, ranges: [] })) });
      }
      const shown = new Set(query ? [] : recent);
      grouped(listed.filter(command => !shown.has(command.id)), labels.commands);
      // What was typed is answered best first, whichever group that is in.
      if (query) out.sort((a, b) => b.hits[0]!.score - a.hits[0]!.score);
    }
    for (const source of live) {
      const own = got[source.id];
      if (!own) { out.push({ id: "s:" + source.id, label: source.label, hits: [], busy: true }); continue; }
      out.push({ id: "s:" + source.id, label: source.label, busy: own.busy, problem: own.problem, hits: own.items.map(command => ({ command, score: 0, ranges: ranked(query, [command])[0]?.ranges ?? [] })) });
    }
    return out.filter(group => group.hits.length || group.problem);
  }, [commands, recent, page, one, query, live, got, labels]);

  const busy = live.some(source => got[source.id]?.busy ?? true);
  const extra = !groups.some(group => group.hits.length) && query && !busy ? fallback?.(query) ?? null : null;
  const lines = useMemo(() => [...groups.flatMap(group => group.hits.map(hit => ({ key: `${group.id}/${hit.command.id}`, command: hit.command }))), ...extra ? [{ key: "fallback", command: extra }] : []], [groups, extra?.id, extra?.title]);
  const usable = lines.filter(line => !line.command.disabled), current = lines.find(line => line.key === at) ?? usable[0] ?? lines[0];

  useLayoutEffect(() => {
    const on = list.current?.querySelector<HTMLElement>("[data-active]");
    if (!on || !list.current) return;
    if (current === lines[0]) { list.current.scrollTop = 0; return; }
    on.scrollIntoView({ block: "nearest" });
  }, [current?.key]);

  const type = (next: string) => { setText(next); setAt(null); };
  const back = () => { setPages(pages.slice(0, -1)); setAt(null); setText(""); };
  const choose = (command: Command, aside = false) => {
    if (command.disabled || running.has(command.id)) return;
    // Functions are read where they are kept: the list was drawn from the last change one could see.
    const now = page || !registry.get(command.id) ? command : registry.get(command.id)!;
    if (now.children) { setPages([...pages, now]); setText(""); setAt(null); field.current?.focus(); return; }
    close();
    const run = { from: "palette" as const, query, aside: aside && !!now.aside };
    if (!page && registry.get(command.id)) registry.run(command.id, run); else { if (pages[0]) registry.note(pages[0].id); registry.perform(now, run); }
  };
  const press = (event: KeyboardEvent) => {
    if (composing(event) || event.target !== field.current) return;
    const move = (by: number, loop = true) => {
      event.preventDefault();
      if (!lines.length) return;
      const from = current ? lines.indexOf(current) : -1, next = loop ? (from + by + lines.length) % lines.length : Math.min(Math.max(from + by, 0), lines.length - 1);
      setAt(lines[next]!.key);
    };
    if (event.key === "ArrowDown" || event.ctrlKey && !event.shiftKey && event.key === "n") move(1);
    else if (event.key === "ArrowUp" || event.ctrlKey && !event.shiftKey && event.key === "p") move(-1);
    else if (event.key === "PageDown") move(8, false);
    else if (event.key === "PageUp") move(-8, false);
    else if (event.key === "Enter") { event.preventDefault(); if (current && !event.repeat) choose(current.command, event.ctrlKey || event.metaKey); }
    else if (event.key === "Backspace" && !text && page) { event.preventDefault(); back(); }
    else if (event.key === "Tab" && !event.shiftKey && current?.command.children) { event.preventDefault(); choose(current.command); }
  };

  const row = (key: string, hit: Hit) => {
    const { command } = hit, on = current?.key === key, going = running.has(command.id), keys = registry.keysOf(command.id)[0] ?? (typeof command.shortcut === "string" ? command.shortcut : command.shortcut?.[0]);
    return <div key={key} id={`${id}-${key}`} role="option" aria-selected={on} aria-disabled={!!command.disabled || going || undefined} className="du-navigation-palette-item" data-active={on ? "" : undefined} data-danger={command.danger ? "" : undefined}
      onPointerMove={event => {
        // The list moving under a still pointer is not the pointer choosing.
        if (event.clientX === pointer.current.x && event.clientY === pointer.current.y) return;
        pointer.current = { x: event.clientX, y: event.clientY };
        if (!on) setAt(key);
      }}
      onMouseDown={event => event.preventDefault()} onClick={event => choose(command, event.ctrlKey || event.metaKey)}>
      <span className="du-navigation-palette-icon">{going ? <Spinner /> : drawIcon(command.icon)}</span>
      <span className="du-navigation-palette-words"><span className="du-navigation-palette-name"><Highlight ranges={hit.ranges}>{command.title}</Highlight></span>
        {(typeof command.disabled === "string" || command.description) && <span className="du-navigation-palette-detail">{typeof command.disabled === "string" ? command.disabled : command.description}</span>}</span>
      {command.checked && <Icon name="check" className="du-navigation-palette-check" />}
      {on && command.aside && <span className="du-navigation-palette-aside"><Shortcut keys="Mod+Enter" />{command.aside}</span>}
      {command.children ? <Icon name="chevronRight" className="du-navigation-palette-more" /> : keys ? <Shortcut keys={keys} /> : command.meta != null && <span className="du-navigation-palette-meta">{command.meta}</span>}
    </div>;
  };

  return <div ref={panel} role="dialog" aria-modal="true" aria-label={labels.palette} tabIndex={-1} data-du-nav-layer="" data-size={size} className={cx("du-navigation-palette du-navigation-scope", className)} onKeyDown={loopTab}>{wrap(<>
    <div className="du-navigation-palette-head">
      {page ? <IconButton size="sm" icon="arrowLeft" label={labels.back} onClick={() => { back(); field.current?.focus(); }} /> : <Icon name="search" className="du-navigation-palette-search" />}
      {pages.map(page => <span key={page.id} className="du-navigation-palette-page">{page.title}</span>)}
      <input ref={field} className="du-navigation-palette-field" value={text} role="combobox" aria-expanded="true" aria-controls={`${id}-list`} aria-autocomplete="list" aria-activedescendant={current ? `${id}-${current.key}` : undefined}
        aria-label={page?.placeholder ?? placeholder ?? labels.palettePlaceholder} placeholder={page?.placeholder ?? placeholder ?? labels.palettePlaceholder} spellCheck={false} autoComplete="off" onChange={event => type(event.target.value)} onKeyDown={press} />
      {text && <IconButton size="sm" icon="close" label={labels.clear} tabIndex={-1} onClick={() => { type(""); field.current?.focus(); }} />}
      <span className="du-navigation-palette-bar" data-busy={busy && live.length > 0 ? "" : undefined} aria-hidden="true" />
    </div>
    <div ref={list} id={`${id}-list`} role="listbox" aria-label={labels.palette} aria-busy={busy || undefined} className="du-navigation-palette-list du-navigation-scroll">
      {groups.map(group => <div key={group.id} role="group" aria-label={group.label || undefined} className="du-navigation-palette-group">
        {group.label && <div className="du-navigation-palette-label" aria-hidden="true">{group.label}</div>}
        {group.problem && <div className="du-navigation-palette-problem" role="alert"><Icon name="warning" /><span>{group.problem}</span><button type="button" className="du-navigation-palette-retry" onClick={() => { setAgain(again + 1); field.current?.focus(); }}>{labels.retry}</button></div>}
        {group.hits.map(hit => row(`${group.id}/${hit.command.id}`, hit))}
      </div>)}
      {!groups.length && (busy && live.length ? <State kind="loading" /> : <State kind="empty" title={query ? labels.noResult(query) : labels.empty} detail={query && !extra ? labels.noResultHint : undefined} />)}
      {extra && row("fallback", { command: extra, score: 0, ranges: [] })}
    </div>
    <div className="du-navigation-palette-foot">{footer ?? <>
      <span><Shortcut keys="Up" /><Shortcut keys="Down" />{labels.hintMove}</span><span><Shortcut keys="Enter" />{labels.hintRun}</span>
      {page && !text && <span><Shortcut keys="Backspace" />{labels.hintBack}</span>}<span><Shortcut keys="Escape" />{text ? labels.clear : labels.hintClose}</span></>}</div>
    <Announce>{busy ? labels.loading : labels.results(lines.length)}</Announce>
  </>)}</div>;
}
