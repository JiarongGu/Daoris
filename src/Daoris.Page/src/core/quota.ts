import type { Quota } from "../gen/views.ts";
import { duration, ui } from "./translate.ts";

type Window = Pick<Quota, "window" | "period">;

export function windowLength({ period }: Window): number | undefined {
  return period && period.minutes * 60_000;
}

/// Only the driver knows how to read a window ID. Keep it as a label when the driver gave no period.
export function quotaWindow({ period, window }: Window, several = false): string {
  if (!period) return window || ui("accounts.usage");
  return [several && period.allowance, duration(period.minutes * 60), period.model].filter(Boolean).join(" · ");
}

export const severalIn = (windows: readonly Window[]) => new Set(windows.map(q => q.period?.allowance)).size > 1;
