import { useEffect, useState } from "react";
import { instant, lang, ui } from "../core/translate.ts";
import "./deadline-chip.css";

const urgent = 120;   // seconds: the chip turns red in the last two minutes

/// How long is left of a wait as a short figure in the reader's language: whole minutes, and seconds in the last minute.
export function span(seconds: number): string {
  const [unit, value] = seconds > 60 ? (["minute", Math.ceil(seconds / 60)] as const) : (["second", Math.max(0, Math.ceil(seconds))] as const);
  return new Intl.NumberFormat(lang, { style: "unit", unit, unitDisplay: "short" }).format(value);
}

/// What happens to an ask nobody answers, and when: a chip that counts down to the row's deadline, red in the last two minutes (14-window-design §9). The words are the
/// catalogue's; the page only draws the clock.
export function DeadlineChip({ iso }: { iso: string }) {
  const [now, tick] = useState(Date.now());
  useEffect(() => {
    const timer = window.setInterval(() => tick(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, []);
  const left = Math.max(0, (new Date(iso).getTime() - now) / 1000);
  return <time className={left <= urgent ? "chip deadline urgent" : "chip deadline"} dateTime={iso} title={instant(iso)}>{ui("decision.denied", { t: span(left) })}</time>;
}
