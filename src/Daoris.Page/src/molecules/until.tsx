import { ui } from "../core/translate.ts";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";

/// When a wait ends, as its unit gave it (the row's `Deadline`): *until* and the instant, drawn by the time atom in the reader's language, never a date in a sentence.
export function Until({ iso }: { iso: string }) {
  return <Text tone="faint">{ui("state.until")} <Time iso={iso} brief /></Text>;
}
