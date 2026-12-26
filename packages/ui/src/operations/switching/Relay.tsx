// 同一位接着做，只换背后的模型。人不变、现在是谁、接下来问谁、什么跟着走、换过几次，按下之前都看得见。
// 它只说宿主知道的：接替的次序由宿主定，这里不让人挑，也不替谁打包票。要挑人、挑带什么过去，用 SwitchDialog。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useId, type ReactNode } from "react";
import type { Handled, Moment, Participant } from "../types.ts";
import { useWords } from "../Settings.tsx";
import { useAct } from "../parts/act.ts";
import { Problem, When } from "../parts/Bits.tsx";
import { Button, Dialog, DialogClose, Icon, ParticipantMark, type IconName } from "../parts/shared.ts";
import "../base.css";
import "./relay.css";

export interface RelayNext {
  id: string;
  /** 厂家和型号。 */
  name: string;
  /** `ready` 账号可用；`same` 就是现在这个；`off` 现在接不了；`unknown` 没有读到。 */
  state: "ready" | "same" | "off" | "unknown";
  /** 为什么，或什么时候能用。 */
  description?: string;
}

/** 跟着走的，或者不跟着走的一样东西。 */
export interface RelayItem { id: string; label: string; description?: string; icon: IconName; onOpen?: () => void }

export interface RelayStep {
  id: string;
  /** 从哪个模型到哪个模型。没接成时，也是原来想换的方向。 */
  from: string;
  to: string;
  state: "opening" | "done" | "failed";
  /** 谁要换的，或者为什么没接成。 */
  description?: string;
  at?: Moment;
  onOpen?: () => void;
}

/** 看着像、其实是另一回事的几条路。 */
export interface RelayWay { id: string; label: string; description: string; icon: IconName; onSelect: () => void }

export interface RelayPanelProps extends RootProps {
  /** 一直没变的这一位。 */
  who: Participant;
  /** 此刻真正在用的模型。正在等下一个接手、或者还没有哪个做过时，不写。 */
  now?: string;
  /** 此刻怎样。正在等谁接手也写在这里。 */
  said?: ReactNode;
  /** 按次序问的几个。不写就是还没读到。 */
  next?: readonly RelayNext[];
  /** 为什么没读到。 */
  unread?: string;
  keeps: readonly RelayItem[];
  leaves: readonly RelayItem[];
  steps?: readonly RelayStep[];
  ways?: readonly RelayWay[];
}

const nextIcons: Record<RelayNext["state"], IconName> = { ready: "check", same: "circle", off: "alert", unknown: "help" };
const nextTones = { ready: "success", same: "neutral", off: "warning", unknown: "neutral" } as const;
const stepIcons: Record<RelayStep["state"], IconName> = { opening: "clock", done: "check", failed: "alert" };
const stepTones = { opening: "accent", done: "neutral", failed: "warning" } as const;

function Items({ label, items }: { label: string; items: readonly RelayItem[] }) {
  const id = useId();
  return (
    <section aria-labelledby={id}>
      <h4 id={id}>{label}</h4>
      <ul>{items.map(({ id, label, description, icon, onOpen }) => {
        const inner = <><Icon name={icon} size="md" /><span><span>{label}</span>{description && <small>{description}</small>}</span></>;
        return <li key={id}>{onOpen ? <button type="button" onClick={onOpen}>{inner}</button> : <div>{inner}</div>}</li>;
      })}</ul>
    </section>
  );
}

/** 换之前和换过之后都看它：没有按钮，只有说明和去处。 */
export function RelayPanel({ who, now, said, next, unread, keeps, leaves, steps = [], ways = [], className, style, ref }: RelayPanelProps) {
  const w = useWords().relay, id = useId();
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-relay", className)}>
      <div className="du-operations-relay-who">
        <ParticipantMark who={who} size="lg" />
        <span><strong>{who.name}</strong>{now && <span>{w.now(now)}</span>}</span>
        {said && <span role="status">{said}</span>}
      </div>
      <section aria-labelledby={`${id}-next`}>
        <h4 id={`${id}-next`}>{w.next}</h4>
        {next?.length ? <>
          <p>{w.order}</p>
          <ol>{next.map(({ id, name, state, description }) => (
            <li key={id} data-state={state} data-tone={nextTones[state]}>
              <span>{name}</span>
              <span><Icon name={nextIcons[state]} size="sm" />{description ?? w.standing[state]}</span>
            </li>
          ))}</ol>
        </> : <p>{next ? w.none : unread ?? w.reading}</p>}
      </section>
      <div className="du-operations-relay-goes"><Items label={w.keeps} items={keeps} /><Items label={w.leaves} items={leaves} /></div>
      <section aria-labelledby={`${id}-steps`}>
        <h4 id={`${id}-steps`}>{w.steps}</h4>
        {steps.length ? <ol className="du-operations-relay-steps">{steps.map(({ id, from, to, state, description, at, onOpen }) => {
          const inner = <><Icon name={stepIcons[state]} size="md" /><span><span>{w.way(from, to)}</span><small>{[w.stepStates[state], description].filter(Boolean).join(" · ")}</small></span>{at !== undefined && <When at={at} />}</>;
          return <li key={id} data-tone={stepTones[state]}>{onOpen ? <button type="button" onClick={onOpen}>{inner}</button> : <div>{inner}</div>}</li>;
        })}</ol> : <p>{w.noSteps}</p>}
      </section>
      {ways.length > 0 && <Items label={w.ways} items={ways.map(({ onSelect, ...way }) => ({ ...way, onOpen: onSelect }))} />}
    </div>
  );
}

export interface RelayDialogProps {
  /** 中间的说明，和 `RelayPanel` 收的一样。 */
  panel: RelayPanelProps;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** 请下一个来接。被拒绝时写在这里，窗口不关。 */
  onRelay: () => Handled;
  /** 现在不能换的真实原因。 */
  blocked?: string;
  /** 先要做的那件事，例如让它停一下。 */
  first?: { label: string; run: () => Handled };
}

export function RelayDialog({ open, onOpenChange, onRelay, blocked, first, panel }: RelayDialogProps) {
  const words = useWords(), w = words.relay, act = useAct(), { name } = panel.who;
  return (
    <Dialog open={open} onOpenChange={onOpenChange} width="lg" title={w.title(name)} description={w.detail(name)} busy={!!act.busy} footerStart={act.error ? <Problem>{act.error}</Problem> : blocked ?? w.goesOn}
      footer={<>
        <DialogClose><Button disabled={!!act.busy}>{words.close}</Button></DialogClose>
        {first && <Button busy={act.busy === "first"} disabled={!!act.busy} onClick={() => act.run("first", first.run)}>{first.label}</Button>}
        <Button variant="solid" data-command="move" busy={act.busy === "relay"} busyLabel={w.going} disabledReason={blocked} onClick={() => act.run("relay", onRelay, () => onOpenChange(false))}>{w.go}</Button>
      </>}>
      <RelayPanel {...panel} />
    </Dialog>
  );
}
