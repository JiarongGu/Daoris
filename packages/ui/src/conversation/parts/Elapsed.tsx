// How long. Only a run that is still going starts the clock, and only its own figures are drawn again.
import { elapsed, useNow } from "../core/clock";
import { useWords } from "../ConversationProvider";
import type { Moment } from "../types";
import "../base.css";

export function Elapsed({ from, to, live, prefix }: { from?: Moment; to?: Moment; live?: boolean; prefix?: (time: string) => string }) {
  const words = useWords(), now = useNow(!!live && from !== undefined), ms = elapsed(from, to, now);
  // Less than a second is no length worth reading, whether it is over or has just begun.
  if (ms === undefined || ms < 1000 || !live && to === undefined) return null;
  const said = words.duration(ms);
  return <span className="du-conversation-time" role={live ? "timer" : undefined} aria-live="off">{prefix ? prefix(said) : said}</span>;
}
