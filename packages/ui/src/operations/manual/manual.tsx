// 人亲手接过去做一段，再交还。接手时对方停住不抢，交还时把做过什么说清楚。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useState, type ReactNode } from "react";
import { useWords } from "../settings.tsx";
import type { Handled, Moment, Participant } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { CountdownText, Elapsed, Problem } from "../parts/bits.tsx";
import { Button, Checkbox, Dialog, DialogClose, Icon, ParticipantMark, RadioGroup, TextArea, Field } from "../parts/shared.ts";
import "../base.css";
import "./manual.css";

export interface TakeoverBarProps extends RootProps {
  /** asked：对方请人来做一步；mine：人正在做；elsewhere：别的设备或别人正在做；returning：正在交还。 */
  state: "asked" | "mine" | "elsewhere" | "returning";
  agent: Participant;
  /** asked 时要人做什么；mine 时提醒正在做的是什么。 */
  task?: string;
  /** elsewhere 时是谁、在哪里。 */
  holder?: string;
  since?: Moment;
  /** 到这一刻还没人接，对方就自己想办法。 */
  until?: Moment;
  onTake?: () => Handled;
  /** 交还。需要写交代时在这里打开 GiveBackDialog。 */
  onGiveBack?: () => Handled;
  /** 不接，让对方跳过这一步。 */
  onDecline?: () => Handled;
  end?: ReactNode;
}

/** 贴在画面或终端上方的一条，让人始终知道现在是谁在动手。 */
export function TakeoverBar({ state, agent, task, holder, since, until, onTake, onGiveBack, onDecline, end, className, style, ref }: TakeoverBarProps) {
  const words = useWords(), w = words.manual, act = useAct();
  const title = state === "asked" ? w.asked(agent.name) : state === "mine" ? w.mine : state === "elsewhere" ? w.elsewhere(holder ?? w.someone) : w.returning(agent.name);
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-takeover", className)} data-state={state} data-tone={state === "asked" ? "warning" : state === "elsewhere" ? "neutral" : "info"} role={state === "asked" ? "alert" : "status"}>
      <span className="du-operations-takeover-mark"><ParticipantMark who={agent} size="sm" /><i><Icon name={state === "asked" ? "chat" : "keyboard"} size="xs" /></i></span>
      <div className="du-operations-takeover-words">
        <strong>{title}{state === "mine" && since !== undefined && <span className="du-operations-quiet"> <Elapsed from={since} live /></span>}</strong>
        <span>{task ?? (state === "mine" ? w.mineDetail(agent.name) : state === "elsewhere" ? w.elsewhereDetail : "")}{state === "asked" && until !== undefined && <> · <CountdownText to={until} prefix={w.waits} /></>}</span>
      </div>
      <div className="du-operations-acts">
        {end}
        {state === "asked" && onDecline && <Button size="sm" variant="ghost" busy={act.busy === "no"} disabled={act.busy === "take"} onClick={() => act.run("no", onDecline)}>{w.decline}</Button>}
        {(state === "asked" || state === "elsewhere") && onTake && <Button size="sm" variant="solid" icon="keyboard" busy={act.busy === "take"} disabled={act.busy === "no"} onClick={() => act.run("take", onTake)}>{state === "asked" ? w.take : w.takeHere}</Button>}
        {state === "mine" && onGiveBack && <Button size="sm" variant="solid" icon="undo" busy={act.busy === "back"} onClick={() => act.run("back", onGiveBack)}>{w.giveBack}</Button>}
      </div>
      <Problem onClose={act.clear}>{act.error}</Problem>
    </div>
  );
}

export type GiveBackNext = "go-on" | "check" | "wait";

export interface GiveBackDraft {
  note: string;
  /** 告诉对方的那几件。 */
  told: string[];
  next: GiveBackNext;
}

export interface GiveBackDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  agent: Participant;
  /** 人接手期间发生的事，由宿主看出来：改了哪些文件、跑了哪些命令、打开过哪些页面。 */
  done?: readonly { id: string; label: string; description?: string }[];
  onGiveBack: (draft: GiveBackDraft) => Handled;
}

export function GiveBackDialog({ open, onOpenChange, agent, done = [], onGiveBack }: GiveBackDialogProps) {
  const words = useWords(), w = words.manual, act = useAct(), clear = act.clear;
  const [note, setNote] = useState(""), [left, setLeft] = useState<readonly string[]>([]), [next, setNext] = useState<GiveBackNext>("go-on");
  useEffect(() => { if (open) { setNote(""); setLeft([]); setNext("go-on"); clear(); } }, [open, clear]);
  return (
    <Dialog open={open} onOpenChange={onOpenChange} width="md" busy={!!act.busy} title={w.backTitle(agent.name)} description={w.backDetail}
      onSubmit={() => act.run("back", () => onGiveBack({ note: note.trim(), told: done.map((one) => one.id).filter((id) => !left.includes(id)), next }), () => onOpenChange(false))}
      footer={<><DialogClose><Button disabled={!!act.busy}>{w.keep}</Button></DialogClose><Button type="submit" variant="solid" busy={!!act.busy}>{w.giveBack}</Button></>}>
      <div className="du-operations du-operations-stack">
        {done.length > 0 && (
          <fieldset className="du-operations-fieldset">
            <legend>{w.changed}</legend>
            {done.map((one) => <Checkbox key={one.id} checked={!left.includes(one.id)} label={one.label} description={one.description} onChange={(on: boolean) => setLeft(on ? left.filter((id) => id !== one.id) : [...left, one.id])} />)}
          </fieldset>
        )}
        <Field label={w.note} optional><TextArea value={note} onChange={setNote} minRows={2} maxRows={8} placeholder={w.noteHint} data-autofocus="" /></Field>
        <Field label={w.next} group><RadioGroup<GiveBackNext> value={next} onChange={setNext} options={(["go-on", "check", "wait"] as const).map((value) => ({ value, label: w.nexts[value], description: w.nextDetails[value] }))} /></Field>
        <Problem>{act.error}</Problem>
      </div>
    </Dialog>
  );
}
