// 做得好不好、有没有在原地打转。复核的结论、一轮轮的修补、绕圈时怎么拉回来。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useId, useState, type ReactNode } from "react";
import { Disclosure } from "../../foundation/Disclosure.tsx";
import { RadioGroup } from "../../forms/choice/Choice.tsx";
import type { Attempt, LoopFinding } from "../core/loops.ts";
import { useWords } from "../Settings.tsx";
import type { GateVerdict, Handled, Moment, RepairRound, Tone } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Card, Problem, When, Who } from "../parts/Bits.tsx";
import { Button, Dialog, DialogClose, Field, Icon, TextArea, type IconName, Badge, Empty } from "../parts/shared.ts";
import "../base.css";
import "./quality.css";

const verdictIcon: Record<GateVerdict["state"], IconName> = { todo: "circleDashed", running: "circleDot", passed: "success", changes: "alert", rejected: "failure", failed: "circleMinus", waived: "minus" };
const verdictTone: Record<GateVerdict["state"], Tone> = { todo: "neutral", running: "accent", passed: "success", changes: "warning", rejected: "danger", failed: "danger", waived: "neutral" };

export interface OwnDecision { state: "passed" | "changes" | "rejected"; text: string }
/** 以前看过的一轮。 */
export interface ReviewRound { id: string; title: string; at?: Moment; verdicts: readonly GateVerdict[] }

export interface ReviewGateProps extends RootProps<HTMLElement> {
  verdicts: readonly GateVerdict[];
  title?: string;
  /** 要看的是什么：摘要、版本、链接。 */
  children?: ReactNode;
  /** 哪一条是自己的。给了 onDecide 就能在这里表态。 */
  me?: string;
  onDecide?: (verdict: string, decision: OwnDecision) => Handled;
  rounds?: readonly ReviewRound[];
  onOpen?: (verdict: string) => void;
  onAsk?: (verdict: string) => Handled;
  /** 人决定不等这一位。必须写理由。 */
  onWaive?: (verdict: string, reason: string) => Handled;
  /** 放行之后做的事，例如“合进去”。全部通过前按不了，并说明还差谁。 */
  pass?: { label: string; onPass: () => Handled };
}

/** 几位复核者各自看过没有、结论是什么、还差谁。 */
export function ReviewGate({ verdicts, title, children, me, onDecide, rounds = [], onOpen, onAsk, onWaive, pass, className, style, ref }: ReviewGateProps) {
  const words = useWords(), w = words.quality, act = useAct(), holding = verdicts.filter((one) => one.holds), gate = { open: verdicts.length > 0 && !holding.length, holding }, mine = onDecide && verdicts.find((one) => one.id === me);
  const [waiving, setWaiving] = useState<GateVerdict>(), [open, setOpen] = useState(false), [reason, setReason] = useState("");
  return (
    <Card className={className} style={style} ref={ref} title={title ?? w.title} icon={gate.open ? "shieldCheck" : "shield"} tone={gate.open ? "success" : "neutral"} description={gate.open ? w.clear : verdicts.length ? w.waitingFor(gate.holding.length) : undefined} flush
      actions={pass && <Button size="sm" variant="solid" busy={act.busy === "pass"} disabledReason={gate.open ? undefined : w.notYet(gate.holding.map((one) => one.who.name))} onClick={() => act.run("pass", pass.onPass)}>{pass.label}</Button>}>
      {children && <div className="du-operations-review-subject">{children}</div>}
      {!verdicts.length ? <Empty art={<Icon name="shield" size="xl" />} title={w.none} description={w.noneDetail} /> : (
        <ul className="du-operations-verdicts">
          {verdicts.map((one) => {
            const stale = !!one.stale && one.state !== "running" && one.state !== "todo";
            const body = (
              <>
                <span className="du-operations-verdict-mark" data-tone={stale ? "neutral" : verdictTone[one.state]}><Icon name={stale ? "history" : verdictIcon[one.state]} size="md" label={stale ? w.stale : w.states[one.state]} /></span>
                <span className="du-operations-verdict-words">
                  <span><Who who={one.who} role={one.angle} />{one.required === false && <Badge>{words.optional}</Badge>}</span>
                  <small>{stale ? w.staleDetail : one.text ?? w.states[one.state]}{!stale && !!one.open && <> · {w.open(one.open)}</>}{one.at !== undefined && <> · <When at={one.at} /></>}</small>
                </span>
              </>
            );
            return (
              <li key={one.id} data-state={one.state} data-stale={stale || undefined}>
                {onOpen ? <button type="button" onClick={() => onOpen(one.id)}>{body}</button> : <div>{body}</div>}
                <div className="du-operations-acts">
                  {onAsk && one !== mine && (stale || one.state === "changes" || one.state === "failed" || one.state === "todo") && <Button size="sm" variant="ghost" busy={act.busy === one.id} disabled={!!act.busy && act.busy !== one.id} onClick={() => act.run(one.id, () => onAsk(one.id))}>{one.state === "todo" ? w.ask : w.again}</Button>}
                  {onWaive && gate.holding.includes(one) && <Button size="sm" variant="ghost" onClick={() => { act.clear(); setReason(""); setWaiving(one); setOpen(true); }}>{w.waive}</Button>}
                </div>
              </li>
            );
          })}
        </ul>
      )}
      {mine && <OwnVerdict key={`${mine.state}${mine.stale}`} verdict={mine} onDecide={(decision) => onDecide!(mine.id, decision)} />}
      {rounds.length > 0 && (
        <Disclosure title={w.earlier(rounds.length)} className="du-operations-review-earlier">
          <ol>{rounds.map((round) => <li key={round.id}><p><b>{round.title}</b>{round.at !== undefined && <When at={round.at} />}</p>
            <ul>{round.verdicts.map((one) => <li key={one.id}>{one.who.name}：{w.states[one.state]}{one.text && `，${one.text}`}</li>)}</ul></li>)}</ol>
        </Disclosure>
      )}
      {act.error && !open && <div style={{ padding: "var(--du-space-2) var(--du-space-4)" }}><Problem onClose={act.clear}>{act.error}</Problem></div>}
      {onWaive && (
        <Dialog open={open} onOpenChange={setOpen} width="sm" busy={act.busy === "waive"} title={waiving && w.waiveTitle(waiving.who.name)} description={w.waiveDetail}
          onSubmit={() => { if (waiving && reason.trim()) act.run("waive", () => onWaive(waiving.id, reason.trim()), () => setOpen(false)); }}
          footer={<><DialogClose><Button disabled={!!act.busy}>{words.cancel}</Button></DialogClose><Button type="submit" variant="solid" busy={act.busy === "waive"} disabledReason={reason.trim() ? undefined : w.needReason}>{w.waive}</Button></>}>
          <div className="du-operations du-operations-stack"><Field label={w.reason} required><TextArea value={reason} onChange={setReason} minRows={2} placeholder={w.reasonHint} /></Field><Problem>{act.error}</Problem></div>
        </Dialog>
      )}
    </Card>
  );
}

/** 轮到自己：通过、要改还是不行。要改和不行都要说明白。 */
function OwnVerdict({ verdict, onDecide }: { verdict: GateVerdict; onDecide: (decision: OwnDecision) => Handled }) {
  const words = useWords(), w = words.quality, act = useAct(), said = verdict.state !== "todo" && verdict.state !== "running" && !verdict.stale;
  const [writing, setWriting] = useState(!said), [state, setState] = useState<OwnDecision["state"]>(), [text, setText] = useState(verdict.text ?? "");
  if (!writing) return <div className="du-operations-own"><Button size="sm" variant="ghost" icon="edit" onClick={() => setWriting(true)}>{w.edit}</Button></div>;
  const explain = state === "changes" || state === "rejected";
  return (
    <form className="du-operations-own" onSubmit={(event) => { event.preventDefault(); if (state && (text.trim() || !explain)) act.run("decide", () => onDecide({ state, text: text.trim() }), () => setWriting(false)); }}>
      <Field label={w.yours} group description={verdict.stale ? w.yoursStale : undefined}>
        <RadioGroup layout="inline" value={state ?? null} onChange={(next) => setState(next as OwnDecision["state"])} options={(["passed", "changes", "rejected"] as const).map((value) => ({ value, label: w.states[value] }))} />
      </Field>
      <Field label={w.say} required={explain} optional={!explain}><TextArea value={text} onChange={setText} minRows={2} placeholder={explain ? w.sayWhy : undefined} /></Field>
      <Problem onClose={act.clear}>{act.error}</Problem>
      <div className="du-operations-acts">
        {said && <Button size="sm" variant="ghost" onClick={() => setWriting(false)}>{w.keep}</Button>}
        <Button size="sm" type="submit" variant="solid" busy={act.busy === "decide"} disabledReason={!state ? w.yours : explain && !text.trim() ? w.needReason : undefined}>{w.send}</Button>
      </div>
    </form>
  );
}

export interface RepairRoundsProps extends RootProps<HTMLElement> {
  rounds: readonly RepairRound[];
  /** 最多修几轮。到了就该停下来问人。 */
  most?: number;
  onOpen?: (round: string) => void;
}

/** 一轮一列：还剩几个问题。往下走是好事，不动或往上就该留意。 */
export function RepairRounds({ rounds, most, onOpen, className, style, ref }: RepairRoundsProps) {
  const words = useWords(), w = words.quality, top = Math.max(1, ...rounds.map((round) => Math.max(round.open, round.found)));
  const last = rounds[rounds.length - 1], before = rounds[rounds.length - 2];
  const trend = !last ? undefined : last.open === 0 ? "clear" : !before ? undefined : last.open < before.open ? "down" : last.open > before.open ? "up" : "flat";
  const tone: Record<NonNullable<typeof trend>, Tone> = { clear: "success", down: "success", flat: "warning", up: "danger" };
  return (
    <Card className={className} style={style} ref={ref} title={w.rounds} icon="refresh" description={last && w.roundNow(last.number, last.open)} actions={<>{trend && <Badge tone={tone[trend]}>{w.trends[trend]}</Badge>}{most !== undefined && last && <Badge tone={last.number >= most && last.open > 0 ? "danger" : "neutral"}>{w.most(last.number, most)}</Badge>}</>}>
      {!rounds.length ? <Empty art={<Icon name="refresh" size="xl" />} title={w.noRounds} /> : (
        <ol className="du-operations-rounds">
          {rounds.map((round) => {
            const said = w.roundIs(round.number, round.found, round.fixed, round.open);
            const body = <><span className="du-operations-rounds-bar" aria-hidden="true"><i style={{ height: `${(round.found / top) * 100}%` }} /><b style={{ height: `${(round.open / top) * 100}%` }} /></span><strong aria-hidden="true">{round.open}</strong><small aria-hidden="true">{w.round(round.number)}</small><span className="du-foundation-hidden">{said}</span></>;
            return <li key={round.id} title={[said, round.text].filter(Boolean).join("\n")}>{onOpen ? <button type="button" onClick={() => onOpen(round.id)}>{body}</button> : <div>{body}</div>}</li>;
          })}
          {most !== undefined && Array.from({ length: Math.max(0, Math.min(8, most - rounds.length)) }, (_, at) => <li key={`left-${at}`} aria-hidden="true" data-left=""><div><span className="du-operations-rounds-bar" /><strong>·</strong><small>{w.round(rounds.length + at + 1)}</small></div></li>)}
        </ol>
      )}
    </Card>
  );
}

export interface LoopChoice {
  id: string;
  title: string;
  description?: string;
  icon?: IconName;
  recommended?: boolean;
  /** 选它之前要人写几句，例如新的思路。 */
  asks?: string;
  disabled?: string;
}

export interface LoopNoticeProps extends RootProps<HTMLElement> {
  finding: LoopFinding;
  /** 判断依据的那些尝试，从里面挑出相关的给人看。 */
  attempts: readonly Attempt[];
  /** 怎么拉回来：换个思路、换人、收窄范围、停下来问。由宿主给。 */
  choices: readonly LoopChoice[];
  onSelect: (choice: string, words?: string) => Handled;
  /** 不算绕圈，接着做。 */
  onDismiss?: () => Handled;
  /** 已经先停下来等人决定。 */
  paused?: boolean;
}

/** 发现在原地打转。先摆证据，再给几条出路；人说不是，就让它继续。 */
export function LoopNotice({ finding, attempts, choices, onSelect, onDismiss, paused, className, style, ref }: LoopNoticeProps) {
  const words = useWords(), w = words.loop, act = useAct(), name = useId();
  const [picked, setPicked] = useState(choices.find((one) => one.recommended && !one.disabled)?.id), [text, setText] = useState("");
  const choice = choices.find((one) => one.id === picked), evidence = attempts.filter((one) => finding.attempts.includes(one.id));
  const why = !choice ? w.needChoice : choice.asks && !text.trim() ? w.needWords : undefined;
  return (
    <section style={style} ref={ref} className={cx("du-operations du-operations-loop", className)} data-tone="warning" role="alert">
      <header><span className="du-operations-loop-mark"><Icon name="refresh" size="lg" /></span><div><strong>{w.titles[finding.kind](finding.count)}</strong><p>{paused ? w.paused : w.still}</p></div></header>
      <ol className="du-operations-loop-track" aria-label={w.evidence}>
        {evidence.map((one) => (
          <li key={one.id} data-result={one.result}>
            <Icon name={one.result === "failed" ? "close" : one.result === "passed" ? "check" : "minus"} size="xs" label={w.results[one.result]} />
            <span><span>{one.text}</span>{(one.description ?? one.sign) && <small className="du-operations-mono">{one.description ?? one.sign}</small>}</span>
            <small>{one.open !== undefined && w.left(one.open)}{one.open !== undefined && one.at !== undefined && " · "}<When at={one.at} /></small>
          </li>
        ))}
      </ol>
      <RadioGroup layout="cards" size="sm" columns={1} aria-label={w.ways} value={picked ?? null} disabled={!!act.busy} onChange={setPicked} options={choices.map((one) => ({
        value: one.id, icon: one.icon, label: one.title, disabledReason: one.disabled, description: one.description, note: one.recommended ? words.recommended : undefined,
      }))} />
      {choice?.asks && <TextArea aria-label={choice.asks} placeholder={choice.asks} value={text} onChange={setText} minRows={2} maxRows={6} disabled={!!act.busy} />}
      <Problem onClose={act.clear}>{act.error}</Problem>
      <footer>
        {onDismiss && <Button variant="ghost" busy={act.busy === "no"} disabled={act.busy === "go"} onClick={() => act.run("no", onDismiss)}>{w.dismiss}</Button>}
        <Button variant="solid" busy={act.busy === "go"} disabled={act.busy === "no"} disabledReason={why} onClick={() => choice && act.run("go", () => onSelect(choice.id, choice.asks ? text.trim() : undefined))}>{w.go}</Button>
      </footer>
    </section>
  );
}
