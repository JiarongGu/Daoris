import { instant } from "../core/translate.ts";

/// An instant as the reader's language writes it; the machine-readable value rides along.
export function Time({ iso }: { iso: string }) {
  return <time className="time" dateTime={iso}>{instant(iso)}</time>;
}
