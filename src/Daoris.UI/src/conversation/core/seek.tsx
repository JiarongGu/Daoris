// What is being gone to, told to everything that could hide it. A fold opens for it by itself, so the cards hand nothing down to each other.
import { createContext, use, useEffect, useState, useSyncExternalStore, type ElementType, type HTMLAttributes, type Ref } from "react";
import { useControlled } from "../../foundation/hooks.ts";
import type { ConversationEntry, ConversationPlace } from "../types";
import type { Sought } from "./find";

/** Whether a place is behind a fold. */
export type Inside = (place: Sought) => boolean;

/** What the reader opened and closed by hand: the entry and the name of the fold in it. */
export type Folds = Record<string, boolean>;

export interface Seeking {
  folds: Folds;
  subscribe: (listener: () => void) => () => void;
  /** What folds are open for, the newest last. The list is another one whenever it changes. */
  held: () => readonly Sought[];
  now: () => Sought | undefined;
  /** Goes to the next place. What was open only in passing closes behind it. */
  go: (next: Sought, passing: boolean) => void;
  /** Whatever is open for the last place stays so. */
  keep: () => void;
}

export function createSeeking(folds: Folds = {}): Seeking {
  const listeners = new Set<() => void>();
  let held: readonly Sought[] = [], passing = false;
  return {
    folds,
    subscribe: listener => { listeners.add(listener); return () => listeners.delete(listener); },
    held: () => held,
    now: () => held.at(-1),
    go: (next, step) => {
      held = [...(passing ? held.slice(0, -1) : held).filter(({ key }) => key !== next.key), next];
      passing = step;
      for (const listener of listeners) listener();
    },
    keep: () => { passing = false; },
  };
}

const none = createSeeking();
export const SeekingContext = createContext(none);
export const EntryContext = createContext<string | undefined>(undefined);
export const PartContext = createContext<string | undefined>(undefined);

/** What the flow offers to what is laid over it. */
export interface FlowFrame {
  seeking: Seeking;
  /** The strip above everything that scrolls. */
  head: HTMLElement | null;
  /** Whether an entry is drawn at all in the view that is chosen. */
  shows: (entry: ConversationEntry) => boolean;
  /** The way to open what the words are in, when that is not the flow itself. */
  openerOf: (place: ConversationPlace) => (() => void) | undefined;
  /** Ends a walk from place to place: what is open stays open and the last mark goes. */
  rest: () => void;
}
export const FrameContext = createContext<FlowFrame | undefined>(undefined);

/** A part that can be gone to. The elements inside it know which one they are in. */
export function Part({ id, as: Tag = "div", ...rest }: { id: string; as?: ElementType; ref?: Ref<HTMLElement | null> } & HTMLAttributes<HTMLElement>) {
  return <PartContext value={id}><Tag data-part={id} {...rest} /></PartContext>;
}

const same = (seeking: Seeking, entry: string | undefined, inside: Inside) => entry === undefined ? "" : seeking.held().filter(one => one.entry === entry && inside(one)).map(({ key }) => key).join("\0");

const foldIn = (entry: string | undefined, name: string) => entry === undefined ? undefined : `${entry}/${name}`;

/** A fold that also opens for what is gone to in it. Closed by hand it stays closed for the same place. It is found again by its name when it is drawn anew, somewhere else in its entry or after the reader was away. */
export function useFoldable(name: string, inside: Inside, held?: boolean, initial = false, onChange?: (open: boolean) => void): [open: boolean, turn: () => void] {
  const seeking = use(SeekingContext), entry = use(EntryContext), key = foldIn(entry, name), [own, setOwn] = useControlled(held, (key === undefined ? undefined : seeking.folds[key]) ?? initial, onChange), [refused, setRefused] = useState<readonly string[]>([]);
  const read = () => same(seeking, entry, inside), found = useSyncExternalStore(seeking.subscribe, read, read), keys = found ? found.split("\0") : [], open = own || keys.some(key => !refused.includes(key));
  return [open, () => {
    if (key !== undefined) seeking.folds[key] = !open;
    if (!open) return setOwn(true);
    setRefused(keys);
    if (own) setOwn(false);
  }];
}

/** How the reader left a fold of this entry. Nothing, when they never touched it. */
export function useLeft(): (name: string) => boolean | undefined {
  const { folds } = use(SeekingContext), entry = use(EntryContext);
  return name => { const key = foldIn(entry, name); return key === undefined ? undefined : folds[key]; };
}

/** The place that is gone to, when it is in this entry and in here. */
export function useSoughtIn(inside: Inside): Sought | undefined {
  const seeking = use(SeekingContext), entry = use(EntryContext);
  const read = () => { const now = seeking.now(); return now && now.entry === entry && inside(now) ? now : undefined; };
  return useSyncExternalStore(seeking.subscribe, read, read);
}

/** The place that is gone to, when it is in the part around this element. */
export function useSought(): Sought | undefined {
  const own = use(PartContext);
  return useSoughtIn(({ part, text }) => part === own && !!text);
}

/** Whether something held back here has to be shown, because the place that is gone to is in it. Once shown it stays: words that shrink again behind the reader would move everything below them. */
export function useUncovered(hides: (sought: Sought) => boolean): boolean {
  const sought = useSought(), [shown, setShown] = useState(false);
  if (!shown && sought && hides(sought)) setShown(true);
  return shown;
}

/** Has a view of its own bring the line into sight. It measures itself only once it is on screen, so it is asked over a few frames. */
export function useBrought(sought: Sought | undefined, bring: (sought: Sought) => void) {
  useEffect(() => {
    if (!sought) return;
    let frame = 0, left = 6;
    const again = () => { bring(sought); if (--left > 0) frame = requestAnimationFrame(again); };
    again();
    return () => cancelAnimationFrame(frame);
    // Only another place is another reason to move.
  }, [sought]);
}
