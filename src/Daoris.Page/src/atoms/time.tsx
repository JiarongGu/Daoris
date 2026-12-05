import { instant, short } from "../core/translate.ts";
import { useAge } from "../core/age.ts";

/// An instant as the reader's language writes it (`short`: the clock for today, else the day); the machine-readable value rides along and the whole is the tip.
export function Time({ iso, brief = false }: { iso: string; brief?: boolean }) {
  return <time className="time" dateTime={iso} title={brief ? instant(iso) : undefined}>{brief ? short(iso) : instant(iso)}</time>;
}

/// An instant with words of its own (a countdown to it), under the class given; the whole instant is the tip.
export function Stamp({ iso, className, tip, children }: { iso: string; className: string; tip: string; children: string }) {
  return <time className={className} dateTime={iso} title={tip}>{children}</time>;
}

/// How long ago an instant was, as a short figure that keeps itself current; the whole instant is the tip.
export function Age({ iso }: { iso: string }) {
  return <time className="time" dateTime={iso} title={instant(iso)}>{useAge(iso)}</time>;
}
