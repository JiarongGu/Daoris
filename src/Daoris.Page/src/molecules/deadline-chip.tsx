import { instant } from "../core/translate.ts";
import { useCountdown } from "../core/countdown.ts";
import { Stamp } from "../atoms/time.tsx";
import "./deadline-chip.css";

/// What happens to an ask nobody answers, and when: a chip that counts down to the row's deadline, red near its end (14-window-design §9). The page only draws the clock.
export function DeadlineChip({ iso }: { iso: string }) {
  const { text, urgent } = useCountdown(iso);
  return <Stamp className={urgent ? "chip deadline urgent" : "chip deadline"} iso={iso} tip={instant(iso)}>{text}</Stamp>;
}
