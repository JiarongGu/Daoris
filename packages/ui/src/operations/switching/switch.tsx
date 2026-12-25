// 半路换人、换型号。对方的窗口有多大、带什么过去、哪些只带摘要，换之前就看得清楚。
import { CheckInput } from "../../foundation/check.tsx";
import { useEffect, useId, useMemo, useState } from "react";
import { carried, fitCarry, roomOf, sizeOf, wayOf, type CarryItem, type CarryWay } from "../core/carry.ts";
import type { LimitLevel } from "../core/limits.ts";
import { useWords } from "../settings.tsx";
import type { Handled, Participant } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Problem } from "../parts/bits.tsx";
import { Button, Dialog, DialogClose, Field, Icon, ParticipantMark, Segmented, TextArea, useLatest, type IconName, Badge } from "../parts/shared.ts";
import "../base.css";
import "./switch.css";

export interface SwitchTarget {
  who: Participant;
  /** 对方一次能装多少字元。 */
  window: number;
  /** 给它开工留的余地。默认留两成。 */
  reserve?: number;
  limit?: LimitLevel;
  /** 适合在哪里，或者为什么推荐。 */
  detail?: string;
  recommended?: boolean;
  /** 不能换过去的原因。 */
  blocked?: string;
}

const itemIcon: Record<CarryItem["kind"], IconName> = { talk: "chat", file: "file", decision: "flag", output: "terminal", memory: "bookmark", rule: "shield" };

export interface CarryListProps {
  items: readonly CarryItem[];
  plan: Readonly<Record<string, CarryWay>>;
  onChange: (plan: Record<string, CarryWay>) => void;
  /** 装得下多少。 */
  room: number;
  disabled?: boolean;
}

/** 带什么过去。上面一条按种类分色，超出的部分看得见；每一件可以原样、只带摘要、不带。 */
export function CarryList({ items, plan, onChange, room, disabled }: CarryListProps) {
  const words = useWords(), w = words.switching, total = carried(items, plan), over = total > room, scale = Math.max(total, room, 1);
  const best = useMemo(() => fitCarry(items, room), [items, room]), fits = carried(items, best) <= room;
  return (
    <div className="du-operations du-operations-carry">
      <div className="du-operations-carry-head">
        <h4>{w.carries}</h4>
        <span data-over={over || undefined} role="status">{over ? w.over(words.size(total - room)) : w.fits(words.size(total), words.size(room))}</span>
        {over && fits && <Button size="xs" variant="soft" tone="accent" disabled={disabled} onClick={() => onChange(best)}>{w.makeFit}</Button>}
      </div>
      <div className="du-operations-carry-bar" role="img" aria-label={w.fits(words.size(total), words.size(room))}>
        {items.map((item, at) => { const size = sizeOf(item, plan); return size > 0 && <i key={item.id} data-hue={at % 8 + 1} data-brief={wayOf(item, plan) === "brief" || undefined} style={{ inlineSize: `${(size / scale) * 100}%` }} title={`${item.label} · ${words.size(size)}`} />; })}
        <b style={{ insetInlineStart: `${(room / scale) * 100}%` }} />
      </div>
      <ul>
        {items.map((item, at) => {
          const way = wayOf(item, plan);
          return (
            <li key={item.id} data-way={way}>
              <span className="du-operations-carry-mark" data-hue={at % 8 + 1}><Icon name={itemIcon[item.kind]} size="sm" /></span>
              <span className="du-operations-carry-words"><span>{item.label}</span><small>{words.size(sizeOf(item, plan))}{item.detail && ` · ${item.detail}`}</small></span>
              {item.fixed ? <Badge icon="lock">{w.always}</Badge> : (
                <Segmented<CarryWay> size="sm" aria-label={w.wayOf(item.label)} value={way} disabled={disabled} onChange={(next: CarryWay) => onChange({ ...plan, [item.id]: next })}
                  options={(["whole", "brief", "leave"] as const).filter((one) => one !== "brief" || item.brief !== undefined).map((one) => ({ value: one, label: w.ways[one] }))} />
              )}
            </li>
          );
        })}
      </ul>
    </div>
  );
}

export interface SwitchRequest {
  to: string;
  plan: Record<string, CarryWay>;
  note: string;
}

export interface SwitchDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  from: Participant;
  targets: readonly SwitchTarget[];
  items: readonly CarryItem[];
  /** 选了一个人。宿主可以据此重新量一遍大小。 */
  onTarget?: (who: string) => void;
  onSwitch: (request: SwitchRequest) => Handled;
}

export function SwitchDialog({ open, onOpenChange, from, targets, items, onTarget, onSwitch }: SwitchDialogProps) {
  const words = useWords(), w = words.switching, act = useAct(), name = useId(), clear = act.clear, tell = useLatest(onTarget);
  const [to, setTo] = useState<string>(), [plan, setPlan] = useState<Record<string, CarryWay>>({}), [note, setNote] = useState("");
  const target = targets.find((one) => one.who.id === to), room = target ? roomOf(target) : 0;
  const take = (id: string) => {
    const next = targets.find((one) => one.who.id === id);
    if (!next) return;
    setTo(id);
    // 换一个窗口大小不同的人，带法要重新配。
    setPlan(fitCarry(items, roomOf(next)));
    tell(id);
  };
  useEffect(() => {
    if (!open) return;
    clear(); setNote("");
    const first = targets.find((one) => one.recommended && !one.blocked) ?? targets.find((one) => !one.blocked && one.limit !== "spent");
    if (first) take(first.who.id); else setTo(undefined);
    // 只在打开时重选：开着的时候名单变了，不改动人已经选好的。
  }, [open]);
  const over = carried(items, plan) > room, why = !target ? w.needTarget : over ? w.tooMuch : undefined;
  return (
    <Dialog open={open} onOpenChange={onOpenChange} width="lg" title={w.title} description={w.detail(from.name)} busy={!!act.busy}
      footer={<><DialogClose><Button disabled={!!act.busy}>{words.cancel}</Button></DialogClose><Button variant="solid" busy={!!act.busy} busyLabel={w.going} disabledReason={why} onClick={() => to && act.run("switch", () => onSwitch({ to, plan: Object.fromEntries(items.map((item) => [item.id, wayOf(item, plan)])), note: note.trim() }), () => onOpenChange(false))}>{target ? w.go(target.who.name) : w.goAny}</Button></>}>
      <div className="du-operations du-operations-stack">
        <div className="du-operations-options du-operations-targets" role="radiogroup" aria-label={w.to}>
          {targets.map((one) => (
            <label key={one.who.id} className="du-operations-option">
              <CheckInput type="radio" name={name} checked={one.who.id === to} disabled={!!one.blocked || !!act.busy} onChange={() => take(one.who.id)} />
              <ParticipantMark who={one.who} size="sm" />
              <span className="du-operations-option-words">
                <span>{one.who.name}{one.recommended && <Badge tone="accent">{words.recommended}</Badge>}{one.limit === "close" && <Badge tone="warning">{words.limits.close}</Badge>}{one.limit === "spent" && <Badge tone="danger">{words.limits.spent}</Badge>}</span>
                <span>{one.blocked ?? [one.who.maker, one.who.model].filter(Boolean).join(" ")}</span>
                <span>{[words.size(one.window), one.detail].filter(Boolean).join(" · ")}</span>
              </span>
            </label>
          ))}
        </div>
        {target && <CarryList items={items} plan={plan} room={room} disabled={!!act.busy} onChange={setPlan} />}
        <Field label={w.note} optional><TextArea value={note} onChange={setNote} minRows={2} maxRows={6} placeholder={w.noteHint} /></Field>
        <Problem>{act.problem}</Problem>
      </div>
    </Dialog>
  );
}
