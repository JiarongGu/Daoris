import type { PromptAttachment, PromptQuote, QueuedPrompt } from "@daoris/ui/prompt";
import type { KeptFile, PendingInput, Row } from "../gen/views.ts";
import { detach, inline, retry, without } from "../core/materials.ts";
import { pictureOf, type Pictures } from "../core/pictures.ts";
import { union, type Actions, type Draft } from "../core/press.ts";
import { label, say, ui } from "../core/translate.ts";

/// What a card draws of a file: a picture, a text or neither.
export const formOf = (file?: KeptFile) => !file ? "text" as const : pictureOf(file) ? "image" as const : "file" as const;

/// The files of a draft as cards: those that are ready, those still being read, and by name those that could not be read or kept. A picture is drawn once its
/// card comes into sight. One the last window lost can only be picked again.
export function attachmentsOf({ materials = [], reading, unreadable, lost = [] }: Pick<Draft, "materials" | "reading" | "unreadable" | "lost">, pictures: Pictures,
  current: readonly { name: string; revision: number }[] = []): PromptAttachment[] {
  const replaces = new Map(current.map(({ name, revision }) => [name, revision]));
  return [
    ...materials.map(({ name, text, file }): PromptAttachment => {
      const picture = pictureOf(file);
      return { id: name, name, kind: formOf(file), loadPreview: picture ? pictures.small(picture) : undefined, state: "ready", acts: file && !picture ? ["remove"] : undefined,
        size: file?.bytes, lines: file ? undefined : text.split("\n").length, detail: file || text ? undefined : ui("materials.empty"),
        caution: replaces.has(name) ? ui("materials.replaces", { number: String(replaces.get(name)) }) : undefined };
    }),
    ...[...reading?.keys() ?? []].map((name): PromptAttachment => ({ id: name, name, state: "loading" })),
    ...[...unreadable?.keys() ?? []].map((name): PromptAttachment => ({ id: "unreadable/" + name, name, state: "failed", problem: ui("materials.unreadable") })),
    ...lost.map((name): PromptAttachment => ({ id: "lost/" + name, name, state: "failed", problem: ui("materials.lost"), acts: ["remove"] })),
  ];
}

/// What can be done with those cards.
export function fileActs(actions: Actions, key: string) {
  const failed = (ids: readonly string[]) => retry(actions, key, ids.map(id => id.slice("unreadable/".length)));
  return {
    onRemove(id: string) {
      const { unreadable, lost } = actions.draft(key), name = id.slice(id.indexOf("/") + 1);
      if (id.startsWith("unreadable/")) actions.edit(key, { unreadable: without(unreadable, new Set([name])) });
      else if (id.startsWith("lost/")) actions.edit(key, { lost: union(lost?.filter(item => item !== name)) });
      else detach(actions, key, id);
    },
    onRetry: (id: string) => void failed([id]),
    onRetryAll: (ids: readonly string[]) => void failed(ids),
    onUnpack: (id: string) => inline(actions, key, id),
    onClear: () => actions.edit(key, { materials: undefined, reading: undefined, unreadable: undefined, lost: undefined }),
  };
}

/// The passages the words answer. A passage has no name of its own, so its place among them is what tells it apart.
export const quotesOf = ({ quotes = [] }: Draft): PromptQuote[] => quotes.map(({ text, from }, i) => ({ id: String(i), text, from: from && say(from) }));

export function addQuote(actions: Actions, key: string, text: string, from?: string) {
  actions.edit(key, { quotes: [...actions.draft(key).quotes ?? [], { text, from: from ? { key: "views.who", args: { name: from } } : undefined }] });
}
export function removeQuote(actions: Actions, key: string, id: string) {
  const { quotes = [] } = actions.draft(key);
  actions.edit(key, { quotes: quotes.length > 1 ? quotes.toSpliced(Number(id), 1) : undefined });
}

// An offered message is with the agent, which has not read it. Everything else waits its turn.
const stages: Record<string, QueuedPrompt["state"]> = { "status.offered": "steering" };

/// The messages the agent has not taken up yet, in the order it will. One that is only for the agent comes without words and goes by whose it is.
export const queueOf = ({ queue = [] }: Row): QueuedPrompt[] => queue.map((item: PendingInput) =>
  ({ id: String(item.number), text: item.text || (item.files?.length ? "" : say(item.author)), attachments: item.files?.length, state: stages[item.state.key] ?? "waiting", problem: label(item.state) }));
