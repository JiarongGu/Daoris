/*
  送到哪一步了。四步各有所指：已发出是离开这里，已送达是对方那边收到，已读到是进了它的上下文，已收下是它回了话。
  只画确认过的，后面的步骤不猜。
*/
import { ParticipantMark } from "../../conversation/parts/person.tsx";
import { Button } from "../../foundation/button.tsx";
import { useNow } from "../../foundation/hooks.ts";
import { Icon } from "../../foundation/icon.tsx";
import { momentText } from "../core/format.ts";
import { PickerChip } from "../parts/chip.tsx";
import type { Delivery, DeliveryStage, Handled } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../../conversation/base.css";
import "../styles/queue.css";

export const deliveryStages: readonly DeliveryStage[] = ["sent", "delivered", "read", "accepted"];
const rank = (stage: Delivery["stage"]) => stage === "none" ? -1 : deliveryStages.indexOf(stage);

/** 几位收件人里走得最慢的一步，只有每一位都到了才算到。停住的不参与。 */
export function slowestStage(deliveries: readonly Delivery[]): Delivery["stage"] {
  const going = deliveries.filter(item => !item.problem);
  return (going.length ? going : deliveries).reduce<Delivery["stage"]>((least, item) => rank(item.stage) < rank(least) ? item.stage : least, "accepted");
}

function Ticks({ stage, failed }: { stage: Delivery["stage"]; failed?: boolean }) {
  if (failed) return <Icon name="alert" size={14} />;
  if (stage === "none") return <Icon name="clock" size={14} />;
  return (
    <svg viewBox="0 0 22 16" width="19" height="14" className="du-prompt-ticks" data-stage={stage} aria-hidden="true">
      <path d="m2 8.5 3.6 3.6L13 4.4" />{stage !== "sent" && <path d="m9.6 11.2 1 1L18.4 4.4" />}
    </svg>
  );
}

export interface DeliveryTrailProps {
  delivery: Delivery;
  onRetry?: ((id: string) => Handled) | undefined;
  onWithdraw?: ((id: string) => Handled) | undefined;
  onNudge?: ((id: string) => Handled) | undefined;
}

/** 一位收件人的四步。 */
export function DeliveryTrail({ delivery, onRetry, onWithdraw, onNudge }: DeliveryTrailProps) {
  const words = usePromptWords();
  const now = useNow(0);
  const { id, to, stage, at = {}, problem, reply } = delivery;
  const reached = rank(stage);
  return (
    <div className="du-prompt-trail">
      <div className="du-prompt-trail-who"><ParticipantMark who={to} size={20} /><b>{to.name}</b></div>
      <ol>
        {deliveryStages.map((step, i) => {
          const done = i <= reached, stuck = !!problem && i === reached + 1;
          return (
            <li key={step} data-done={done || undefined} data-stuck={stuck || undefined} aria-current={i === reached ? "step" : undefined}>
              <span className="du-prompt-trail-dot">{stuck ? <Icon name="close" size={9} /> : done ? <Icon name="check" size={9} /> : null}</span>
              <span>{words.delivery.stages[step]}</span><time>{done && at[step] !== undefined ? momentText(at[step]!, now, words) : stuck ? words.delivery.stuck : ""}</time>
            </li>
          );
        })}
      </ol>
      {reply && <p className="du-prompt-trail-reply">{reply}</p>}
      {problem && <p className="du-prompt-trail-problem">{problem}</p>}
      {(problem && onRetry) || (reached < 2 && onWithdraw) || (reached >= 1 && reached < 3 && !problem && onNudge) ? (
        <div className="du-prompt-trail-acts">
          {reached < 2 && onWithdraw && <Button size="xs" variant="ghost" action={() => onWithdraw(id)}>{words.delivery.withdraw}</Button>}
          {reached >= 1 && reached < 3 && !problem && onNudge && <Button size="xs" action={() => onNudge(id)}>{words.delivery.nudge}</Button>}
          {problem && onRetry && <Button size="xs" action={() => onRetry(id)}>{words.delivery.retry}</Button>}
        </div>
      ) : null}
    </div>
  );
}

export interface DeliveryReceiptProps extends Omit<DeliveryTrailProps, "delivery"> { deliveries: readonly Delivery[] }

/** 消息下面的一小枚，按开看每一位走到哪。 */
export function DeliveryReceipt({ deliveries, ...acts }: DeliveryReceiptProps) {
  const words = usePromptWords();
  if (deliveries.length === 0) return null;
  const failed = deliveries.filter(item => item.problem).length;
  const stage = slowestStage(deliveries);
  // 有几位走得更远时，说最远的那一步有几位到了。
  const far = deliveries.reduce<Delivery["stage"]>((most, item) => rank(item.stage) > rank(most) ? item.stage : most, "none");
  const count = deliveries.filter(item => item.stage === far).length;
  const text = failed ? deliveries.length > 1 ? words.delivery.trouble(failed) : deliveries[0]!.problem! : far === "none" ? words.delivery.none : words.delivery.summary(words.delivery.stages[far], count, deliveries.length);
  return (
    <PickerChip className="du-prompt-receipt" icon={<Ticks stage={failed ? stage : far} failed={failed > 0} />} tone={failed ? "danger" : "neutral"} arrow={false} title={words.delivery.trail} width={300} align="end" aria-label={`${words.delivery.trail}：${text}`}
      panel={() => <div className="du-prompt-panel">{deliveries.map(item => <div key={item.id} className="du-prompt-panel-section"><DeliveryTrail delivery={item} {...acts} /></div>)}</div>}>
      {text}
    </PickerChip>
  );
}
