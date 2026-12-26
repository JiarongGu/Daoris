// 半路换人、换型号。对方的窗口有多大、带什么过去、哪些只带摘要，换之前就看得清楚。
import { useEffect, useState } from "react";
import { commandKey, isComposing, type RootProps } from "../../foundation/utils.ts";
import { carried, sizeOf, wayOf, type CarryItem, type CarryPlan, type CarryWay } from "../core/carry.ts";
import type { LimitLevel } from "../core/limits.ts";
import { fold } from "../../foundation/search.ts";
import { useWords } from "../Settings.tsx";
import type { Handled, Participant } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Problem } from "../parts/Bits.tsx";
import { Button, cx, Dialog, DialogClose, Field, Icon, ParticipantMark, RadioGroup, SearchField, Segmented, TextArea, useLatest, type IconName, Badge } from "../parts/shared.ts";
import "../base.css";
import "./switch.css";

export interface CarryMiss { id: string; label: string; description?: string }

export interface SwitchTarget {
  who: Participant;
  /** 对方一次能装多少字元。 */
  window?: number;
  /** 扣掉它开工要留的余地，还装得下多少。不写就不算装不装得下。 */
  room?: number;
  /** 宿主替它配好的带法：什么原样带，什么只带摘要。 */
  plan?: CarryPlan;
  limit?: LimitLevel;
  /** 换给它就看不到的，例如它读不了的图。 */
  misses?: readonly CarryMiss[];
  /** 适合在哪里，或者为什么推荐。 */
  description?: string;
  recommended?: boolean;
  /** 不能换过去的原因。 */
  blocked?: string;
}

const itemIcon: Record<CarryItem["kind"], IconName> = { talk: "chat", file: "file", decision: "flag", output: "terminal", memory: "bookmark", rule: "shield" };

export interface CarryListProps extends RootProps {
  items: readonly CarryItem[];
  plan: Readonly<Record<string, CarryWay>>;
  onChange: (plan: Record<string, CarryWay>) => void;
  /** 装得下多少。不知道就不写。 */
  room?: number | undefined;
  /** 宿主配好的、装得下的带法。给了，超出时才有“帮我配到装得下”。 */
  fitted?: CarryPlan | undefined;
  disabled?: boolean;
}

/** 带什么过去。上面一条按种类分色，超出的部分看得见；每一件可以原样、只带摘要、不带。 */
export function CarryList({ items, plan, onChange, room, fitted, disabled, className, style, ref }: CarryListProps) {
  const words = useWords(), w = words.switching, total = carried(items, plan), over = room !== undefined && total > room, scale = Math.max(total, room ?? 0, 1);
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-carry", className)}>
      <div className="du-operations-carry-head">
        <h4>{w.carries}</h4>
        {room !== undefined && <span data-over={over || undefined} role="status">{over ? w.over(words.size(total - room)) : w.fits(words.size(total), words.size(room))}</span>}
        {over && fitted && <Button size="xs" variant="soft" tone="accent" disabled={disabled} onClick={() => onChange({ ...fitted })}>{w.makeFit}</Button>}
      </div>
      {room !== undefined && <div className="du-operations-carry-bar" role="img" aria-label={w.fits(words.size(total), words.size(room))}>
        {items.map((item, at) => { const size = sizeOf(item, plan); return size > 0 && <i key={item.id} data-hue={at % 8 + 1} data-brief={wayOf(item, plan) === "brief" || undefined} style={{ inlineSize: `${(size / scale) * 100}%` }} title={`${item.label} · ${words.size(size)}`} />; })}
        <b style={{ insetInlineStart: `${(room / scale) * 100}%` }} />
      </div>}
      <ul>
        {items.map((item, at) => {
          const way = wayOf(item, plan);
          return (
            <li key={item.id} data-way={way}>
              <span className="du-operations-carry-mark" data-hue={at % 8 + 1}><Icon name={itemIcon[item.kind]} size="sm" /></span>
              <span className="du-operations-carry-words"><span>{item.label}</span><small>{[item.size !== undefined && words.size(sizeOf(item, plan)), item.description].filter(Boolean).join(" · ")}</small></span>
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

export interface SwitchFormProps {
  /** 现在由谁做。 */
  from: Participant;
  targets: readonly SwitchTarget[];
  items?: readonly CarryItem[];
  /** 选了一个人。宿主可以据此重新量一遍大小。 */
  onTarget?: (who: string) => void;
  onSwitch: (request: SwitchRequest) => Handled;
}

const nothing: readonly CarryItem[] = [], seekable = 6;

/** 挑谁来接、带什么过去、留一句话。放在哪里、按钮怎么摆由外面定。 */
function useSwitch({ targets, items = nothing, onTarget, onSwitch }: SwitchFormProps, open = true, done?: () => void) {
  const words = useWords(), w = words.switching, act = useAct(), clear = act.clear, tell = useLatest(onTarget), [query, setQuery] = useState("");
  const [to, setTo] = useState<string>(), [plan, setPlan] = useState<Record<string, CarryWay>>({}), [note, setNote] = useState("");
  const target = targets.find((one) => one.who.id === to), room = target?.room;
  const take = (id: string) => {
    const next = targets.find((one) => one.who.id === id);
    if (!next) return;
    setTo(id);
    // 换一个人，带法跟着换成配给他的那份。
    setPlan({ ...next.plan });
    tell(id);
  };
  useEffect(() => {
    if (!open) return;
    clear(); setNote(""); setQuery("");
    const first = targets.find((one) => one.recommended && !one.blocked) ?? targets.find((one) => !one.blocked && one.limit !== "spent");
    if (first) take(first.who.id); else setTo(undefined);
    // 只在打开时重选：开着的时候名单变了，不改动人已经选好的。
  }, [open]);
  const shown = targets.filter(({ who }) => !query.trim() || fold([who.name, who.role, who.maker, who.model].join(" ")).includes(fold(query.trim())));
  const over = room !== undefined && carried(items, plan) > room, why = !target ? w.needTarget : over ? w.tooMuch : undefined;
  const misses: readonly CarryMiss[] = target ? [...target.misses ?? [], ...items.filter((item) => wayOf(item, plan) === "leave").map(({ id, label }) => ({ id, label, description: w.left }))] : [];
  const go = () => { if (to && !why) act.run("switch", () => onSwitch({ to, plan: Object.fromEntries(items.map((item) => [item.id, wayOf(item, plan)])), note: note.trim() }), done); };
  return {
    busy: !!act.busy, go,
    confirm: <Button variant="solid" busy={!!act.busy} busyLabel={w.going} disabledReason={why} onClick={go}>{target ? w.go(target.who.name) : w.goAny}</Button>,
    body: (
      <div className="du-operations du-operations-stack">
        {targets.length > seekable && <SearchField size="sm" label={w.find} value={query} onChange={setQuery} />}
        <RadioGroup layout="cards" size="sm" aria-label={w.to} value={to ?? null} disabled={!!act.busy} onChange={take} options={shown.map((one) => ({
          value: one.who.id, disabledReason: one.blocked, icon: <ParticipantMark who={one.who} size="sm" />, note: one.recommended ? words.recommended : undefined,
          label: <>{one.who.name}{one.limit === "close" && <Badge size="sm" tone="warning">{words.limits.close}</Badge>}{one.limit === "spent" && <Badge size="sm" tone="danger">{words.limits.spent}</Badge>}</>,
          description: [one.who.role, [one.who.maker, one.who.model].filter(Boolean).join(" "), one.window !== undefined && words.size(one.window), one.description].filter(Boolean).join(" · "),
        }))} />
        {!shown.length && <p className="du-operations-quiet">{words.noMatch(query.trim())}</p>}
        {target && items.length > 0 && <CarryList items={items} plan={plan} room={room} fitted={target.plan} disabled={!!act.busy} onChange={setPlan} />}
        {misses.length > 0 && <div role="group" aria-label={w.misses} aria-live="polite" className="du-operations-misses">
          <h4>{w.misses}</h4>
          <ul>{misses.map(({ id, label, description }) => <li key={id}><Icon name="minus" size="sm" /><span>{label}{description && <small>{description}</small>}</span></li>)}</ul>
        </div>}
        <Field label={w.note} optional><TextArea value={note} onChange={setNote} minRows={2} maxRows={6} placeholder={w.noteHint} /></Field>
        <Problem>{act.error}</Problem>
      </div>
    ),
  };
}

/** 直接放在页面或旁边栏里的一份。Ctrl 加回车交出去，Esc 不交了。 */
export function SwitchForm({ onCancel, className, style, ref, ...props }: SwitchFormProps & { onCancel?: () => void } & RootProps<HTMLElement>) {
  const words = useWords(), { body, confirm, busy, go } = useSwitch(props);
  return (
    <section style={style} ref={ref} aria-label={words.switching.title} className={cx("du-operations du-operations-stack", className)} onKeyDown={(event) => {
      if (event.defaultPrevented || isComposing(event)) return;
      if (event.key === "Enter" && commandKey(event)) { event.preventDefault(); go(); }
      else if (event.key === "Escape" && onCancel && !busy) { event.preventDefault(); event.stopPropagation(); onCancel(); }
    }}>
      {body}
      <div className="du-operations-acts">{confirm}{onCancel && <Button variant="ghost" disabled={busy} onClick={onCancel}>{words.cancel}</Button>}</div>
    </section>
  );
}

export interface SwitchDialogProps extends SwitchFormProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
}

/** 同一份，放在对话框里。办成了就关上。 */
export function SwitchDialog({ open, onOpenChange, ...props }: SwitchDialogProps) {
  const words = useWords(), w = words.switching, { body, confirm, busy } = useSwitch(props, open, () => onOpenChange(false));
  return (
    <Dialog open={open} onOpenChange={onOpenChange} width="lg" title={w.title} description={w.detail(props.from.name)} busy={busy}
      footer={<><DialogClose><Button disabled={busy}>{words.cancel}</Button></DialogClose>{confirm}</>}>{body}</Dialog>
  );
}
