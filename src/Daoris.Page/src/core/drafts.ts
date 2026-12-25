import { union, type Draft, type Material } from "./press.ts";

export type Kept = { row: string; draft: Draft };
/// A press that left for the host and has not been answered: enough to ask what became of it, and to tell what it said (`draft`) from what the person wrote
/// in its editor (`box`) since. `rewritten` says that they had started over there.
export type Sending = { row: string; verb: string; version: number; operationId: string; box: string; draft: Draft; rewritten?: boolean };

/// Where unsent words outlive the window, and with them the key of every press still on its way.
export type DraftKeeper = {
  read: () => Kept[];
  write: (row: string, draft?: Draft) => void;
  /** `now` gives what is in an editor, so what was sent and is still there is the same thing. */
  sent: (now: (box: string) => Draft) => Sending[];
  /** `alone` says that no editor shows these words any more, so their files are kept with them. */
  sending: (press: Sending, alone?: boolean) => void;
  settled: (operationId: string) => void;
};

const words = "daoris.words/", files = "daoris.files/", sends = "daoris.sent/";

// The opening, a conversation and a task hold the person's own words, and so do a waiting message they are changing and the reason they are giving on a
// card. A wish an agent is drafting from is theirs too, and so is work they are writing out to others. Any other form or a setting belongs to the reading it was
// opened on, so it ends with the window.
const lasting = (row: string) => row === "home" || /^(session|task|branch|queue|ask|assist|act)\//.test(row);
const form = "act/", handsOn = ({ kind }: Draft) => kind === "split";

// Only a text takes room here. A file Daoris keeps is a few words that say where it is.
const named = (material: Material) => material.file ? material : { name: material.name };
// A file is written down once, beside its draft. A press only marks which one it took, and so does a form of what it was begun with.
const mark = ({ text, file }: Material) => file?.path ?? text.length;
type Marked = { name: string; mark: string | number };
const marked = (file: Material): Marked => ({ name: file.name, mark: mark(file) });
// The files and passages an editor holds, by what was written down of them. A file that is not there any more is only its name.
const found = (here: Draft, files?: Marked[]) => files?.map(file => here.materials?.find(kept => kept.name === file.name && mark(kept) === file.mark) ?? file.name) ?? [];
const passages = (here: Draft, quotes: Draft["quotes"]) => quotes?.map(quote => here.quotes?.find(kept => kept.text === quote.text) ?? quote);

/// Keeps drafts in the desktop's own storage, one entry for each place, so typing in one conversation never rewrites another. Files are written
/// once for each selection. Where the texts among them do not fit their names stay, and the editor asks for them again.
export function draftKeeper(storage: Pick<Storage, "getItem" | "setItem" | "removeItem" | "key" | "length">): DraftKeeper {
  const given = new Map<string, Draft["materials"] | null>();
  const put = (key: string, value?: object) => {
    try {
      if (value) storage.setItem(key, JSON.stringify(value)); else storage.removeItem(key);
      return true;
    } catch { return false; }
  };
  // What the person wrote and the presses on their way come before files: where they do not fit, the largest files give way and leave their names.
  const keep = (key: string, value: object) => {
    if (put(key, value)) return;
    const kept = under(files).map(file => ({ key: file.key, list: storage.getItem(file.key)! })).sort((a, b) => b.list.length - a.list.length);
    for (const file of kept) if (put(file.key, (JSON.parse(file.list) as Material[]).map(named)) && put(key, value)) return;
  };
  const under = (...prefixes: string[]) => Array.from({ length: storage.length }, (_, i) => storage.key(i) ?? "").flatMap(key => {
    const prefix = prefixes.find(prefix => key.startsWith(prefix));
    return prefix ? [{ key, prefix, name: key.slice(prefix.length) }] : [];
  });

  function write(row: string, draft?: Draft) {
    if (!lasting(row)) return;
    // Work written out to others is kept from its form, open or put away.
    const open = draft;
    if (row.startsWith(form)) draft = draft && (handsOn(draft) ? draft : draft.aside?.find(handsOn));
    const away = draft !== open || undefined, aside = row.startsWith(form) ? undefined : draft?.aside;
    const { kind, parts, ordered, brought, text, title, role, companion, others, fixedRoles, met, to, back, workspace, repository, room, folder, guessed, direct, quotes, lost, roomy, materials, from, initial, provider, model, effort, account, reading, unreadable, assist } = draft ?? { text: "" } as Draft;
    // A task's folder comes from the repository's registration, which is read again when it is chosen.
    const value = { ...kind === "split" && { kind, parts, ordered, brought: brought && { text: brought.text, quotes: brought.quotes, files: brought.materials?.map(marked) }, away }, aside, assist, from, initial, provider, model, effort, account, text, title, role, companion, others, fixedRoles, met, to, back, workspace, repository, room, guessed, direct, quotes, roomy,
      // A file that is still being read, or could not be, is not here yet. A window that closes now asks for it again.
      lost: union(lost, reading && [...reading.keys()], unreadable && [...unreadable.keys()]), folder: direct || from || !repository ? folder : undefined };
    if (Object.values(value).some(Boolean)) keep(words + row, value); else put(words + row);
    if (materials === given.get(row)) return;
    given.set(row, materials);
    if (!materials?.length) { put(files + row); return; }
    void (put(files + row, materials) || put(files + row, materials.map(named)));
  }

  function read() {
    const all = new Map<string, Kept>();
    for (const { key, prefix, name: row } of under(words, files)) {
      const kept: Kept = all.get(row) ?? { row, draft: { text: "" } };
      try {
        const value = JSON.parse(storage.getItem(key)!);
        if (prefix === words) {
          const draft = value as Draft;
          kept.draft = { ...kept.draft, ...draft, text: draft.text ?? "", lost: union(draft.lost, kept.draft.lost) };
        } else {
          const list = value as (Partial<Material> & { name: string })[];
          const whole = list.filter((file): file is Material => file.text !== undefined);
          kept.draft = { ...kept.draft, materials: whole.length ? whole : undefined,
            lost: union(kept.draft.lost, list.filter(file => file.text === undefined).map(file => file.name)) };
          // A list that lost a file is written again with the next change, so its name is asked for only once.
          given.set(row, whole.length < list.length ? null : kept.draft.materials);
        }
      } catch {
        storage.removeItem(key);
        continue;
      }
      all.set(row, kept);
    }
    // What a form was begun with is the very words and files of the box it came from, so they leave the box once it has gone out.
    for (const { row, draft } of all.values()) if (row.startsWith(form) && draft.brought) {
      const { text, quotes, files } = draft.brought as Brought, here = all.get(row.slice(form.length))?.draft ?? { text: "" };
      draft.brought = { text, quotes: passages(here, quotes), materials: found(here, files).filter(file => typeof file !== "string") };
    }
    for (const kept of all.values()) {
      const { away, ...draft } = kept.draft as Draft & { away?: boolean };
      if (away) kept.draft = { text: "", aside: [draft] };
    }
    return [...all.values()];
  }

  type Brought = Pick<Draft, "text" | "quotes"> & { files?: Marked[] };
  type Sent = Omit<Sending, "operationId" | "draft"> & Pick<Draft, "text" | "quotes" | "from" | "met" | "others" | "to" | "back" | "materials"> & { files: Marked[] };
  function sending({ operationId, draft: { text, quotes, from, met, others, to, back, materials = [] }, ...press }: Sending, alone?: boolean) {
    const sent: Sent = { ...press, text, quotes, from, met, others, to, back, files: materials.map(marked) };
    if (!alone || !materials.length || !put(sends + operationId, { ...sent, materials })) keep(sends + operationId, sent);
  }
  function sent(now: (box: string) => Draft) {
    return under(sends).flatMap(({ key, name: operationId }) => {
      try {
        const { text, quotes, from, met, others, to, back, files, materials, ...press } = JSON.parse(storage.getItem(key)!) as Sent, here = now(press.box);
        const took = found(materials ? { text, materials } : here, files);
        return [{ ...press, operationId, draft: { text, from, met, others, to, back, quotes: passages(here, quotes),
          materials: took.filter(file => typeof file !== "string"), lost: took.filter(file => typeof file === "string") } }];
      } catch {
        // Nothing can be asked about an entry that does not read.
        storage.removeItem(key);
        return [];
      }
    });
  }

  return { read, write, sent, sending, settled: operationId => { put(sends + operationId); } };
}
