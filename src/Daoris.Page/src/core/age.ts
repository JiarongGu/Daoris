import { useEffect, useState } from "react";
import { now } from "./clock.ts";
import { lang } from "./translate.ts";

/// How long ago an instant was, in the reader's language as a short figure (`38 m`): a drawing of the row's `Since` (the moment its unit says it came to stand where it
/// stands), never a judgement of it, told by the page's one clock, for display alone (14-window-design §8). `useAge` redraws it each half minute while shown.
export function ago(iso: string): string {
  const seconds = Math.max(0, Math.floor((now() - new Date(iso).getTime()) / 1000));
  const [unit, value] = seconds < 3600 ? (["minute", Math.floor(seconds / 60)] as const) : seconds < 172800 ? (["hour", Math.floor(seconds / 3600)] as const) : (["day", Math.floor(seconds / 86400)] as const);
  return new Intl.NumberFormat(lang, { style: "unit", unit, unitDisplay: "narrow" }).format(value);
}

export function useAge(iso: string): string {
  const [, redraw] = useState(0);
  useEffect(() => {
    const timer = window.setInterval(() => redraw((n) => n + 1), 30_000);
    return () => window.clearInterval(timer);
  }, []);
  return ago(iso);
}
