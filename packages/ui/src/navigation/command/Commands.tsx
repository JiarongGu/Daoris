import type { RootProps } from "../../foundation/utils.ts";
import { createContext, useContext, useEffect, useId, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore, type ReactNode } from "react";
import { composing, editable, matchesStroke, strokeOf, strokeText, type Stroke } from "../core/keys";
import { useLabels } from "../core/labels";
import { behindModal, Portal } from "../core/Layers";
import { Shortcut } from "../../foundation/Shortcut.tsx";
import { MenuCheckItem, MenuItem, type MenuEntry } from "../overlay/Menu";
import { answer, CommandRegistry, type Bindings, type Command, type CommandSnapshot, type RegistryOptions } from "./registry";
import "../core/tokens.css";
import "./command.css";

const Known = createContext<CommandRegistry | null>(null);
const Scope = createContext<string | null>(null);

export function useCommandRegistry(): CommandRegistry {
  const registry = useContext(Known);
  if (!registry) throw new Error("Commands need a CommandProvider above them.");
  return registry;
}
export const useCommandSnapshot = (): CommandSnapshot => { const registry = useCommandRegistry(); return useSyncExternalStore(registry.subscribe, registry.snapshot, registry.snapshot); };

export interface CommandProviderProps extends Omit<RegistryOptions, "bindings" | "recent"> {
  /** One made outside, to be asked from outside. */
  registry?: CommandRegistry;
  /** What was kept from last time. */
  defaultBindings?: Bindings;
  defaultRecent?: readonly string[];
  children: ReactNode;
}

/** How long a first stroke waits for its second. */
const patience = 1800;

/** Holds the commands of a window and hears its keys. */
export function CommandProvider({ registry: given, defaultBindings, defaultRecent, onBindingsChange, onRecentChange, onError, children }: CommandProviderProps) {
  const [own] = useState(() => given ?? new CommandRegistry({ bindings: defaultBindings, recent: defaultRecent })), registry = given ?? own;
  const [hint, setHint] = useState<{ keys: string; missed: boolean } | null>(null), held = useRef<Stroke[]>([]), timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  useLayoutEffect(() => { registry.options = { ...registry.options, ...onBindingsChange && { onBindingsChange }, ...onRecentChange && { onRecentChange }, ...onError && { onError } }; });
  useEffect(() => {
    const drop = (missed?: string) => {
      clearTimeout(timer.current);
      held.current = [];
      setHint(missed ? { keys: missed, missed: true } : null);
      if (missed) timer.current = setTimeout(() => setHint(null), 1400);
    };
    const key = (event: KeyboardEvent) => {
      if (event.defaultPrevented || composing(event)) return;
      const made = strokeOf(event);
      if (!made) return;
      if (held.current.length && event.key === "Escape") { event.preventDefault(); drop(); return; }
      const target = event.target instanceof Element ? event.target : null, scopes: string[] = [], covered = behindModal(target);
      for (let node = target?.closest<HTMLElement>("[data-du-nav-scope]"); node; node = node.parentElement?.closest<HTMLElement>("[data-du-nav-scope]")) scopes.push(node.dataset.duNavScope!);
      const words = editable(target);
      const found = answer(registry, held.current, stroke => matchesStroke(event, stroke), made, scopes, (command, first) =>
        (!covered || !!command.overDialogs) && (!words || first.ctrl || first.meta || first.alt || /^f\d+$/.test(first.key) || !!command.typing));
      if (found.kind === "none") return;
      event.preventDefault();
      if (found.kind === "wait") {
        held.current = found.strokes;
        clearTimeout(timer.current);
        setHint({ keys: found.strokes.map(stroke => strokeText(stroke)).join(" "), missed: false });
        timer.current = setTimeout(() => drop(), patience);
      } else if (found.kind === "miss") drop(found.strokes.map(stroke => strokeText(stroke)).join(" "));
      else {
        if (held.current.length) drop();
        // A key held down says it once.
        if (found.ready && !event.repeat) registry.run(found.command.id, { from: "shortcut" });
      }
    };
    const away = () => drop();
    window.addEventListener("keydown", key);
    window.addEventListener("blur", away);
    return () => { clearTimeout(timer.current); window.removeEventListener("keydown", key); window.removeEventListener("blur", away); };
  }, [registry]);
  return <Known value={registry}>{children}{hint && <Chord keys={hint.keys} missed={hint.missed} />}</Known>;
}

function Chord({ keys, missed }: { keys: string; missed: boolean }) {
  const labels = useLabels(), [before, after] = (missed ? labels.chordMissed : labels.chord)("\0").split("\0");
  return <Portal open><div className="du-navigation-chord" role="status" data-missed={missed ? "" : undefined}>{before}<Shortcut keys={keys} />{after}</div></Portal>;
}

/** A part of the page with commands of its own. They answer to their keys while the focus is in it, before the window's. */
export function CommandScope({ children, className }: { children: ReactNode; className?: string }) {
  const id = useId();
  return <Scope value={id}><div data-du-nav-scope={id} className={className} style={className ? undefined : { display: "contents" }}>{children}</div></Scope>;
}

/** Makes these commands known for as long as the component that calls this is on the page. */
export function useCommands(commands: readonly Command[]) {
  const registry = useCommandRegistry(), scope = useContext(Scope), kept = useRef<ReturnType<CommandRegistry["add"]>>(null), latest = useRef(commands);
  latest.current = commands;
  useLayoutEffect(() => {
    const own = kept.current = registry.add(latest.current, scope);
    return () => { own.remove(); kept.current = null; };
  }, [registry, scope]);
  useLayoutEffect(() => { kept.current?.update(commands); });
}

/** One command as it stands now, for a button or a menu of the caller's own. */
export function useCommand(id: string) {
  const registry = useCommandRegistry(), { commands, running } = useCommandSnapshot(), command = commands.find(command => command.id === id);
  return { command, busy: running.has(id), shortcut: registry.keysOf(id)[0], disabled: !command || !!command.disabled, run: () => registry.run(id) };
}

/** A command as an item of a menu: its name, its shortcut and whether it can be done all come from the one place it is named. */
export function MenuCommand({ id, children, className, style }: { id: string; children?: ReactNode } & Pick<RootProps, "className" | "style">) {
  const registry = useCommandRegistry(), { command, busy, shortcut, disabled } = useCommand(id);
  if (!command) return null;
  const shared = { icon: command.icon, shortcut, disabled: disabled || busy, description: typeof command.disabled === "string" ? command.disabled : undefined, children: children ?? command.title };
  const act = () => { registry.run(id, { from: "menu" }); };
  return command.checked === undefined ? <MenuItem style={style} className={className} {...shared} danger={command.danger} onSelect={act} /> : <MenuCheckItem style={style} className={className} {...shared} checked={command.checked} onChange={act} />;
}

/** The same as data, for `entries` and `Toolbar`. "-" draws a line. */
export function useCommandEntries(ids: readonly string[]): MenuEntry[] {
  const registry = useCommandRegistry(), { commands, running } = useCommandSnapshot(), list = ids.join("\n");
  return useMemo(() => list.split("\n").flatMap<MenuEntry>(id => {
    if (id === "-") return [{ type: "separator" }];
    const command = commands.find(command => command.id === id);
    if (!command) return [];
    return [{ id, label: command.title, icon: command.icon, shortcut: registry.keysOf(id)[0], danger: command.danger, checked: command.checked, disabled: !!command.disabled || running.has(id),
      description: typeof command.disabled === "string" ? command.disabled : undefined, onSelect: () => { registry.run(id, { from: "menu" }); } }];
  }), [registry, commands, running, list]);
}
