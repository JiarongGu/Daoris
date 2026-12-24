import { begun } from "./press.ts";
import type { Store } from "./store.ts";
import { family } from "./tasks.ts";

/// Words the person wrote somewhere and has not sent. `place` is the page that has them. `form` is the act whose form beside that page they are in, and `away`
/// says that they put it away.
export type Unsent = { key: string; place: string; text: string; form?: string; away?: boolean };

/// Everything of the kind in these conversations and tasks, wherever it waits: in the box of a page, in that of a new direction out of it, or in the form that
/// hands work on. A direction the person put away keeps its words for the next one and waits for nothing. Only the words of those are read, so what is typed elsewhere changes nothing here. What waits at the start of new work is told there.
export function unsentAt({ actions }: Pick<Store, "actions">, at: (place: string) => boolean): Unsent[] {
  return actions.waiting().flatMap(key => {
    const [, kind, place] = /^(?:(branch|act)\/)?((?:session|task)\/.+)$/.exec(key) ?? [];
    if (!place || !at(place)) return [];
    const draft = kind ? actions.draft(key) : undefined, form = kind === "act" ? begun(draft!) ? draft : draft!.aside?.findLast(begun) : undefined;
    const text = form ? begun(form) : kind !== "branch" || draft!.from ? actions.unsent(key) : undefined;
    return text ? [{ key, place, text, ...form && { form: form.kind, ...form !== draft && { away: true } } }] : [];
  });
}

/// What waits in one piece of work: on its own page, in its parts and with whoever works on any of it.
export function unsentIn(store: Store, id: string): Unsent[] {
  const { rows } = store.read();
  let inside: ReadonlySet<string> | undefined;
  return unsentAt(store, place => place === id || (inside ??= family(rows, id)).has(place) && rows.has(place));
}
