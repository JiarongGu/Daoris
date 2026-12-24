import { useSyncExternalStore, type ComponentType } from "react";
import type { DisplayBlock, Tone } from "../gen/views.ts";
import type { Visit } from "./navigation.ts";
import { lang } from "./translate.ts";

/// What an extension shows, as the window reads it. A block names its renderer by kind. The set of renderers is open: whoever has one
/// adds it here, and a block that came before its renderer is drawn by it from then on.

export type { DisplayBlock, Tone, Visit };

/// What a renderer draws from. `inline` asks for something that fits a line of text or a cell.
export interface Drawing<T> { value: T; block: DisplayBlock; visit: Visit; inline: boolean }

export interface Renderer<T> {
  /// The block's data as this renderer needs it, or nothing when it cannot be read. Then the window says so and shows what the
  /// author sent, so a mistake in a contribution is never an empty space.
  read: (data: unknown, block: DisplayBlock) => T | undefined;
  Draw: ComponentType<Drawing<T>>;
}

export class Displays {
  #known = new Map<string, Renderer<never>>();
  #watching = new Set<() => void>();

  /// A kind has one renderer. A second one takes its place until it is taken away again.
  add<T>(kind: string, renderer: Renderer<T>): () => void {
    const before = this.#known.get(kind);
    const added = renderer as unknown as Renderer<never>;
    this.#known.set(kind, added);
    this.#changed();
    return () => {
      if (this.#known.get(kind) !== added) return;
      if (before) this.#known.set(kind, before); else this.#known.delete(kind);
      this.#changed();
    };
  }

  find(kind: string): Renderer<unknown> | undefined {
    return this.#known.get(kind) as unknown as Renderer<unknown> | undefined;
  }

  get kinds(): string[] { return [...this.#known.keys()]; }

  watch = (changed: () => void) => {
    this.#watching.add(changed);
    return () => { this.#watching.delete(changed); };
  };

  #changed() { for (const changed of [...this.#watching]) changed(); }
}

/// The window's renderers.
export const displays = new Displays();

export function useRenderer(kind: string, from: Displays = displays): Renderer<unknown> | undefined {
  return useSyncExternalStore(from.watch, () => from.find(kind), () => from.find(kind));
}

// Reading what an extension sent. Each gives the value or nothing, and nothing in a required part leaves the whole unread.

type Fields = Record<string, unknown>;

export const fieldsOf = (value: unknown): Fields | undefined =>
  value !== null && typeof value === "object" && !Array.isArray(value) ? value as Fields : undefined;

/// Authored words in the reader's language: a plain string, or a map by language whose star is for everyone else.
export function phrase(value: unknown): string | undefined {
  if (typeof value === "string") return value;
  const said = fieldsOf(value);
  const words = said?.[lang] ?? said?.["*"];
  return typeof words === "string" ? words : undefined;
}

export const text = (value: unknown) => typeof value === "string" ? value : undefined;
export const number = (value: unknown) => typeof value === "number" && Number.isFinite(value) ? value : undefined;
export const flag = (value: unknown) => value === true;

const tones = new Set<unknown>(["plain", "live", "good", "warn", "bad"]);
export const tone = (value: unknown, otherwise: Tone = "plain"): Tone => tones.has(value) ? value as Tone : otherwise;

export function every<T>(value: unknown, read: (item: unknown) => T | undefined): T[] | undefined {
  if (!Array.isArray(value)) return undefined;
  const items: T[] = [];
  for (const item of value) {
    const one = read(item);
    if (one === undefined) return undefined;
    items.push(one);
  }
  return items;
}

/// A value in a line: words, a number, or a block that fits there.
export type Cell = string | number | DisplayBlock;

export function cell(value: unknown): Cell | undefined {
  if (typeof value === "number") return number(value);
  if (typeof value === "boolean") return value ? "✓" : "–";
  const block = fieldsOf(value);
  return typeof block?.kind === "string" ? block as unknown as DisplayBlock : phrase(value);
}

/// What a column sorts a cell by. A block sorts by the one value it carries, such as its instant or its length.
export function weight(value: Cell): string | number {
  if (typeof value !== "object") return value;
  const data = fieldsOf(value.data);
  return text(data?.at) ?? number(data?.seconds) ?? number(data?.value) ?? phrase(data?.text) ?? phrase(data?.label) ?? phrase(value.text) ?? "";
}

export const outside = (to: string) => /^https?:\/\//i.test(to);

/// Where a link may lead: a place of this window, or an address for the browser. Anything else is only words.
export const leads = (to: string) => outside(to) || /^(?:home|settings|(?:session|task)\/.+)$/.test(to);

/// A length of time in its two largest units, short enough for a cell.
export function span(seconds: number): string {
  const units = [["day", 86400], ["hour", 3600], ["minute", 60], ["second", 1]] as const;
  let left = Math.max(0, Math.round(seconds));
  const first = units.findIndex(([, size]) => left >= size), from = first < 0 ? units.length - 1 : first;
  return units.slice(from, from + 2).flatMap(([unit, size], i) => {
    const count = Math.floor(left / size);
    left %= size;
    return count || !i ? [new Intl.NumberFormat(lang, { style: "unit", unit, unitDisplay: "short" }).format(count)] : [];
  }).join(" ").replace(/(\d)(?=\p{Script=Han})/gu, "$1 ");
}

/// A quantity as the reader's language writes it.
export function figure(value: number): string {
  return new Intl.NumberFormat(lang, { maximumFractionDigits: 2 }).format(value);
}
