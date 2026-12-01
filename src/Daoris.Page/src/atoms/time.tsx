import { instant, short } from "../core/translate.ts";

/// An instant as the reader's language writes it (`short`: the clock for today, else the day); the machine-readable value rides along and the whole is the tip.
export function Time({ iso, brief = false }: { iso: string; brief?: boolean }) {
  return <time className="time" dateTime={iso} title={brief ? instant(iso) : undefined}>{brief ? short(iso) : instant(iso)}</time>;
}
