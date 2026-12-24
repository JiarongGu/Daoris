import { leadingPeeks, opening, type ReadingHeadProps, type ShelfPeek, type ShelfPeekSource } from "@daoris/ui/outputs";
import { article } from "@daoris/documents";
import type { CopyPage, Row } from "../gen/views.ts";
import { cells, drawing, glances, inspect, lookOf, picture, sealed, type Ask } from "../core/files.ts";
import type { Store } from "../core/store.ts";

/// What a card shows of a file, from the first page of it that was read. Nothing where there is nothing to see, so the file stays a line. A web page or a
/// drawing that is not all here would be drawn wrong, so neither is.
export function peekOf(name: string, page?: CopyPage): ShelfPeek | undefined {
  if (page?.image) return { type: "image", src: page.image };
  const text = page?.text;
  if (!text?.trim() || !glances(name)) return;
  switch (lookOf(name)) {
    case "article": return { type: "markdown", text: article(text) };
    case "table": return { type: "table", rows: cells(opening(text), name).slice(0, 8).map(row => row.slice(0, 6)) };
    case "page": return page!.next === undefined ? { type: "page", html: sealed(text) } : undefined;
    case "image": return page!.next === undefined ? { type: "image", src: drawing(text) } : undefined;
    default: return { type: "text", text };
  }
}

const first = async (store: Store, subject: Row, ask: Ask) => (await inspect(store.actions, subject, { ...ask, offset: 0 })).page;

/// The way to look at a file before it is opened. It is asked for only once its card is in sight, and again when `version` says the file was written.
export const peekAt = (store: Store, subject: Row, path: string, version: unknown): ShelfPeekSource | undefined => glances(path) ? {
  key: [subject.id, path, version].join("\n"),
  load: async () => peekOf(path, await first(store, subject, { mode: picture(path) ? "preview" : "file", path })),
} : undefined;

/// The words a conversation handed back, where they are all it has to show.
export const peekWords = (store: Store, subject: Row, seq: number): ShelfPeekSource => ({
  key: subject.id + "\n" + seq,
  load: async () => {
    const text = (await first(store, subject, { mode: "artifact", path: String(seq) }))?.text;
    return text?.trim() ? { type: "markdown", text, breaks: true } : undefined;
  },
});

/// Files in the order a list shows them: those that can be looked at lead.
export const inOrder = (paths: readonly string[]) => {
  const { cards, rows } = leadingPeeks(paths.map(path => ({ path, peek: glances(path) })));
  return [...cards, ...rows].map(({ path }) => path);
};

/// The way from one file of a list to the one beside it, without going back to the list. `order` is the order the list shows.
export function stepsOf(order: readonly string[], path: string, open: (path: string) => void): ReadingHeadProps["steps"] {
  const at = order.indexOf(path);
  return at >= 0 && { at: at + 1, total: order.length, onStep: by => { const next = order[at + by]; if (next) open(next); } };
}
