// How long. Only a run that is still going starts the clock, and only its own figures are drawn again.
import { duration, elapsed, timerText, useNow } from "../core/clock";
import { useWords } from "../ConversationProvider";
import type { Moment } from "../types";
import "../base.css";

export function Elapsed({ from, to, live, prefix }: { from?: Moment; to?: Moment; live?: boolean; prefix?: (time: string) => string }) {
  const words = useWords(), now = useNow(!!live && from !== undefined), ms = elapsed(from, to, now);
  // An act over in less than a second has no length worth reading.
  if (ms === undefined || !live && (to === undefined || ms < 1000)) return null;
  const said = live ? timerText(ms) : duration(ms, words);
  return <span className="du-conversation-time" role={live ? "timer" : undefined} aria-live="off">{prefix ? prefix(said) : said}</span>;
}
