import type { Actions, Draft } from "./press.ts";

export type Material = { name: string; text: string };

// A file is handed over as its exact UTF-8 text, or named as unreadable: never decoded with replacement characters, never left out unsaid.
const strict = new TextDecoder("utf-8", { fatal: true, ignoreBOM: true });

// A later pick of the same name wins, even if an earlier file finishes reading last.
export async function attach(actions: Actions, row: string, files: readonly File[]) {
  const pending = new Map(actions.draft(row).reading);
  for (const file of files) pending.set(file.name, file);
  actions.edit(row, { reading: pending, unreadable: undefined });
  const contents = await Promise.all(files.map(async file => {
    try { return strict.decode(await file.arrayBuffer()); }
    catch { return undefined; }
  }));
  const draft = actions.draft(row);
  const reading = new Map(draft.reading);
  const materials = new Map(draft.materials?.map(item => [item.name, item]));
  const unreadable = [...draft.unreadable ?? []];
  for (const [i, file] of files.entries()) {
    const { name } = file;
    if (reading.get(name) !== file) continue;
    reading.delete(name);
    const text = contents[i];
    if (text === undefined) unreadable.push(name);
    else materials.set(name, { name, text });
  }
  if (reading.size === draft.reading?.size || !draft.reading) return;
  actions.edit(row, { materials: [...materials.values()], unreadable: unreadable.length ? unreadable : undefined,
    reading: reading.size ? reading : undefined });
}

export function detach(actions: Actions, row: string, name: string) {
  const draft = actions.draft(row);
  const reading = new Map(draft.reading);
  reading.delete(name);
  actions.edit(row, { materials: draft.materials?.filter(m => m.name !== name), reading: reading.size ? reading : undefined });
}

export const handed = (draft: Draft) => draft.materials?.length ? draft.materials : undefined;
