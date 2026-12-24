import { useEffect, useState } from "react";
import { now } from "./clock.ts";
import { lang, ui } from "./translate.ts";

/// The readings the page keeps and adds up before the components draw them. How a reading is drawn, scaled and pointed at is the components' own.

/// A figure nobody reported is `undefined`, never 0. Every chart draws the two differently.
export type Reading = number | undefined;

/// Adds what was reported. Nothing reported adds up to nothing reported.
export function total(values: readonly Reading[]): Reading {
  const known = values.filter(value => value !== undefined);
  return known.length ? known.reduce((sum, value) => sum + value, 0) : undefined;
}

/// A whole or two-decimal figure, in full.
export const exact = (value: number) => new Intl.NumberFormat(lang, { maximumFractionDigits: 2 }).format(value);

/// What a figure reads as, or that nobody reported one.
export const told = (value: Reading, format: (value: number) => string) => value === undefined ? ui("views.unreported") : format(value);

// ---- Days, as the backend counts them in UTC (`2026-12-03`). Each stays that day wherever the reader is.

export const ms = (iso: string) => Date.parse(iso);
const day = 86_400_000, midnight = (name: string) => ms(name + "T00:00:00Z");
export const today = () => new Date(now()).toISOString().slice(0, 10);

export function dayName(iso: string, form: "tick" | "full" = "full"): string {
  return new Intl.DateTimeFormat(lang, { timeZone: "UTC", ...form === "tick" ? { month: "numeric", day: "numeric" } : { month: "short", day: "numeric", weekday: "short" } }).format(midnight(iso));
}

/// Every day from the first to the last named, so a quiet day keeps its place on the axis.
export function daysThrough(names: readonly string[]): string[] {
  const sorted = [...names].sort(), first = sorted[0], last = sorted.at(-1), days: string[] = [];
  if (first && last) for (let at = midnight(first); at <= midnight(last); at += day) days.push(new Date(at).toISOString().slice(0, 10));
  return days;
}

// ---- Live samples.

export type Sample<T> = { at: number; value: T };

/// Keeps the readings that arrive while a view is open, oldest first. It starts empty each time: nothing is filled in for the time before.
export function useSamples<T>(value: T | undefined, at: string | undefined, keep = 180): readonly Sample<T>[] {
  const [samples, add] = useState<readonly Sample<T>[]>([]);
  useEffect(() => {
    if (value === undefined || !at) return;
    const instant = ms(at);
    add(list => list.length && list.at(-1)!.at >= instant ? list : [...list, { at: instant, value }].slice(-keep));
    // The reading's own instant names it. The object is new on every reply.
  }, [at, keep]);
  return samples;
}
