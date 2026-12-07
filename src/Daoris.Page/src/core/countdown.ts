import { useEffect, useState } from "react";
import { now } from "./clock.ts";
import { lang, ui } from "./translate.ts";

const urgentSeconds = 120;   // the chip turns red in the last two minutes

/// How long is left of a wait as a short figure in the reader's language: whole minutes, and seconds in the last minute.
export function span(seconds: number): string {
  const [unit, value] = seconds > 60 ? (["minute", Math.ceil(seconds / 60)] as const) : (["second", Math.max(0, Math.ceil(seconds))] as const);
  return new Intl.NumberFormat(lang, { style: "unit", unit, unitDisplay: "short" }).format(value);
}

/// What a row's deadline means to an ask nobody answers, counted down each second: the catalogue's sentence and whether the end is near (14-window-design §9).
export function useCountdown(iso: string): { text: string; urgent: boolean } {
  const [at, tick] = useState(now);
  useEffect(() => {
    const timer = window.setInterval(() => tick(now()), 1000);
    return () => window.clearInterval(timer);
  }, []);
  const left = Math.max(0, (new Date(iso).getTime() - at) / 1000);
  return { text: ui("decision.denied", { t: span(left) }), urgent: left <= urgentSeconds };
}
