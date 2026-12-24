import type { ReactNode } from "react";
import type { IconLike } from "../core/icon";
import { parseShortcut, sameStroke, type Stroke } from "../core/keys";

export interface CommandRun {
  from: "shortcut" | "palette" | "menu" | "call";
  /** What was typed when it was chosen in the palette. */
  query?: string;
  /** Chosen with Ctrl or ⌘ held: the second way of doing it, named by the command's `aside`. */
  aside?: boolean;
}

/** One thing that can be done, named once. The palette, the menus, the tool bars and the keyboard all read it from here. */
export interface Command {
  id: string;
  title: string;
  group?: string;
  /** An icon's name, or an element. */
  icon?: IconLike;
  description?: string;
  /** Other words it is looked for by: its full pinyin, its English name. */
  keywords?: readonly string[];
  /** "Mod+K", or "Mod+K Mod+S" for two in a row. Several may do the same. */
  shortcut?: string | readonly string[];
  /** Cannot be done now. A text says why. */
  disabled?: boolean | string;
  /** Has a shortcut but is not listed in the palette. */
  hidden?: boolean;
  checked?: boolean;
  danger?: boolean;
  /** At the end of its row in the palette, where there is no shortcut to show. */
  meta?: ReactNode;
  /** Its key alone works while words are being typed. One with Ctrl or Alt does anyway. */
  typing?: boolean;
  /** Works while a dialog covers the page. */
  overDialogs?: boolean;
  /** What Ctrl+Enter does instead, in a few words. */
  aside?: string;
  run?: (run: CommandRun) => void | Promise<unknown>;
  /** Choosing it shows these instead: a second page in the palette. */
  children?: readonly Command[] | ((query: string, signal: AbortSignal) => readonly Command[] | Promise<readonly Command[]>);
  /** The words in the search field on that page. */
  placeholder?: string;
}

interface Entry { commands: readonly Command[]; scope: string | null }
export type Bindings = Readonly<Record<string, readonly string[]>>;
export interface CommandSnapshot { commands: readonly (Command & { scope: string | null })[]; bindings: Bindings; recent: readonly string[]; running: ReadonlySet<string> }

export interface RegistryOptions {
  /** Shortcuts the person chose, by command. An empty list takes a command's shortcut away. */
  bindings?: Bindings;
  recent?: readonly string[];
  onBindingsChange?: (bindings: Bindings) => void;
  onRecentChange?: (recent: readonly string[]) => void;
  onError?: (error: unknown, command: Command) => void;
}

const listOf = (shortcut: Command["shortcut"]): readonly string[] => shortcut === undefined ? [] : typeof shortcut === "string" ? [shortcut] : shortcut;
const face = (command: Command) => JSON.stringify([command.id, command.title, command.group, command.description, command.keywords, command.shortcut, command.disabled, command.hidden, command.checked, command.danger, command.aside, !!command.children]);

/** Everything that can be done now, and by which keys. It knows nothing of the page and can be asked from anywhere. */
export class CommandRegistry {
  private readonly entries = new Map<object, Entry>();
  private readonly hearing = new Set<() => void>();
  private readonly going = new Set<string>();
  private bindings: Bindings;
  private recent: readonly string[];
  private now: CommandSnapshot | null = null;
  options: RegistryOptions;

  constructor(options: RegistryOptions = {}) {
    this.options = options;
    this.bindings = options.bindings ?? {};
    this.recent = options.recent ?? [];
  }

  readonly subscribe = (hear: () => void) => { this.hearing.add(hear); return () => { this.hearing.delete(hear); }; };
  readonly snapshot = (): CommandSnapshot => {
    if (this.now) return this.now;
    // The last one to name a command is the one in force, at the place of the first.
    const commands = new Map<string, Command & { scope: string | null }>();
    for (const { commands: own, scope } of this.entries.values()) for (const command of own) commands.set(command.id, { ...command, scope });
    return this.now = { commands: [...commands.values()], bindings: this.bindings, recent: this.recent, running: new Set(this.going) };
  };
  private changed() { this.now = null; for (const hear of [...this.hearing]) hear(); }

  add(commands: readonly Command[], scope: string | null = null) {
    const token = {};
    this.entries.set(token, { commands, scope });
    this.changed();
    return {
      /** Says so only when something one can see has changed. What a command does is always the newest. */
      update: (next: readonly Command[]) => {
        const before = this.entries.get(token);
        if (!before) return;
        this.entries.set(token, { commands: next, scope });
        if (before.commands.length !== next.length || next.some((command, at) => face(command) !== face(before.commands[at]!))) this.changed();
      },
      remove: () => { if (this.entries.delete(token)) this.changed(); },
    };
  }

  get(id: string): (Command & { scope: string | null }) | undefined {
    let found: (Command & { scope: string | null }) | undefined;
    for (const { commands, scope } of this.entries.values()) for (const command of commands) if (command.id === id) found = { ...command, scope };
    return found;
  }

  keysOf(id: string): readonly string[] { return this.bindings[id] ?? listOf(this.get(id)?.shortcut); }

  /** Null gives a command its own shortcut back. */
  bind(id: string, keys: readonly string[] | null) {
    const { [id]: _, ...rest } = this.bindings;
    this.bindings = keys ? { ...rest, [id]: keys } : rest;
    this.options.onBindingsChange?.(this.bindings);
    this.changed();
  }
  resetBindings() { this.bindings = {}; this.options.onBindingsChange?.(this.bindings); this.changed(); }

  /** Another command that these keys already belong to. One that begins with them counts: it could never be finished. */
  clash(id: string, keys: string): Command | null {
    const own = parseShortcut(keys), scope = this.get(id)?.scope ?? null;
    return this.snapshot().commands.find(other => other.id !== id && (other.scope === scope || other.scope === null || scope === null) && this.keysOf(other.id).some(theirs => {
      const strokes = parseShortcut(theirs), short = Math.min(own.length, strokes.length);
      return own.slice(0, short).every((stroke, at) => sameStroke(stroke, strokes[at]!));
    })) ?? null;
  }

  isRunning(id: string) { return this.going.has(id); }

  /** Does it. False when it cannot be done now, or is under way already. */
  run(id: string, run: CommandRun = { from: "call" }): boolean {
    const command = this.get(id);
    if (!command?.run || command.disabled || this.going.has(id)) return false;
    if (run.from === "palette") this.note(id);
    this.perform(command, run);
    return true;
  }
  /** For one that is not kept here: something a search found. */
  perform(command: Command, run: CommandRun) {
    const fail = (error: unknown) => { if (this.options.onError) this.options.onError(error, command); else console.error(error); };
    try {
      const going = command.run?.(run);
      if (!(going instanceof Promise)) return;
      this.going.add(command.id);
      this.changed();
      void going.catch(fail).finally(() => { this.going.delete(command.id); this.changed(); });
    } catch (error) { fail(error); }
  }
  note(id: string) {
    this.recent = [id, ...this.recent.filter(other => other !== id)].slice(0, 6);
    this.options.onRecentChange?.(this.recent);
    this.changed();
  }
}

export type KeyAnswer = { kind: "none" } | { kind: "wait"; strokes: Stroke[] } | { kind: "run"; command: Command; ready: boolean } | { kind: "miss"; strokes: Stroke[] };

/**
 * What a stroke comes to, after those before it. `scopes` are the parts of the page the focus lies in, the nearest first: their commands go before
 * the window's own.
 */
export function answer(registry: CommandRegistry, before: readonly Stroke[], matches: (stroke: Stroke) => boolean, made: Stroke, scopes: readonly string[], may: (command: Command & { scope: string | null }, first: Stroke) => boolean): KeyAnswer {
  const { commands } = registry.snapshot(), order = [...scopes, null];
  let waits = false;
  for (const scope of order) for (const command of commands) {
    if (command.scope !== scope) continue;
    for (const keys of registry.keysOf(command.id)) {
      const strokes = parseShortcut(keys), first = strokes[0];
      if (!first || strokes.length <= before.length || !may(command, first)) continue;
      if (!before.every((stroke, at) => sameStroke(stroke, strokes[at]!)) || !matches(strokes[before.length]!)) continue;
      if (strokes.length === before.length + 1) return { kind: "run", command, ready: !command.disabled };
      waits = true;
    }
  }
  if (waits) return { kind: "wait", strokes: [...before, made] };
  return before.length ? { kind: "miss", strokes: [...before, made] } : { kind: "none" };
}
