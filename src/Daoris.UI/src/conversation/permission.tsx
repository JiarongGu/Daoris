// An act that waits for the person. It says what would happen, why, and what each answer means from now on.
import { useId, useRef, useState, type KeyboardEvent } from "react";
import { Icon } from "../foundation/icon.tsx";
import { Badge } from "../foundation/status.tsx";
import { Button } from "../foundation/button.tsx";
import { duration, moment, useNow } from "./core/clock";
import { composing, useAction, useSize } from "./core/hooks";
import { Part, useFoldable } from "./core/seek";
import { listOf } from "./core/text";
import { Problem } from "./parts/bar";
import { Fold } from "./parts/fold";
import { StateMark } from "./parts/mark";
import { ParticipantName } from "./parts/person";
import { useWords } from "./provider";
import { actWords, toolIcon, ToolInput, ToolOutputView } from "./tool-card";
import type { ConversationSize, Handled, PermissionAnswer, PermissionChoice, PermissionData } from "./types";
import "./base.css";
import "./asking.css";

export interface PermissionCardProps {
  permission: PermissionData;
  onAnswer?: (answer: PermissionAnswer) => Handled;
  size?: ConversationSize;
}

function Deadline({ at }: { at: number }) {
  const words = useWords(), now = useNow(true), left = at - now;
  return left > 0 ? <span className="du-conversation-time" title={words.permission.expires}>{words.left(duration(left, words))}</span> : null;
}

export function PermissionCard({ permission, onAnswer, size }: PermissionCardProps) {
  const words = useWords(), scale = useSize(size), say = words.permission, answer = useAction(onAnswer), [note, setNote] = useState<string>(), [show, turn] = useFoldable("asked", ({ part }) => part.startsWith("call/asked/"), undefined, permission.risk === "high"), [picked, setPicked] = useState<string>();
  const title = useId(), detail = useId(), acts = useRef<HTMLDivElement>(null);
  const { from, call, state, reason, risk, warning, deadline, answer: given } = permission, waiting = state === "waiting";
  const choices: PermissionChoice[] = permission.choices ?? [
    { id: "once", label: say.once, detail: say.onceDetail, effect: "allow" }, { id: "session", label: say.session, detail: say.sessionDetail, effect: "allow" }, { id: "refuse", label: say.refuse, effect: "refuse" },
  ];
  const give = async (choice: PermissionChoice) => {
    if (answer.busy) return;
    setPicked(choice.id);
    await answer.run({ choice: choice.id, effect: choice.effect, note: choice.effect === "refuse" && note?.trim() ? note.trim() : undefined });
  };
  const refusal = choices.find(({ effect }) => effect === "refuse"), first = choices.find(({ effect }) => effect === "allow");
  // The figures answer from anywhere on the card except while words are typed.
  const keyed = (event: KeyboardEvent) => {
    if (!waiting || composing(event) || event.repeat || event.ctrlKey || event.metaKey || event.altKey || event.target instanceof HTMLTextAreaElement) return;
    const choice = choices[Number(event.key) - 1];
    if (choice && onAnswer) { event.preventDefault(); event.stopPropagation(); void give(choice); }
  };

  const more = !!call && (call.input !== undefined || call.output !== undefined);
  if (!waiting) return <div className="du-conversation du-conversation-settled" data-size={scale}>
    <StateMark state={state === "allowed" ? "done" : state === "pending" ? "waiting" : "stopped"} size={15} />
    <p>
      <span data-part={permission.outcome ? "outcome" : "choice"}>{permission.outcome ?? (given ? say.answered(given.by ?? words.you, given.label) : say[state])}</span>
      <span data-part="title">{permission.title}</span>
      {permission.outcome && given && <span data-part="choice">{say.answered(given.by ?? words.you, given.label)}</span>}
      {given?.note && <q data-part="note">{given.note}</q>}
    </p>
  </div>;
  return <section className="du-conversation du-conversation-card du-conversation-asking" data-waits data-risk={risk} data-size={scale} aria-labelledby={title} onKeyDown={keyed}>
    <header><Badge tone="warning" icon={<StateMark state="needs-you" size={11} />}>{say.waiting}</Badge><ParticipantName who={from} model={false} />{moment(deadline) !== undefined && <Deadline at={moment(deadline)!} />}</header>
    <h4 id={title} data-part="title">{permission.title}</h4>
    {reason && <p className="du-conversation-asking-reason" data-part="reason">{reason}</p>}
    {risk === "high" && warning && <p className="du-conversation-asking-warning" data-part="warning"><Icon name="warning" size={15} />{warning}</p>}
    {call && <div className="du-conversation-asking-act">
      {more ? <button type="button" className="du-conversation-asking-line" aria-expanded={show} aria-controls={detail} onClick={turn}>
        <Icon name={toolIcon(call.kind)} /><span>{actWords({ ...call, state: "needs-you" }, words)}</span>{call.target && <code data-part="call/asked" title={call.target}>{call.target}</code>}<span className="du-conversation-turning"><Icon name="chevronRight" size={14} /></span></button>
        : <p className="du-conversation-asking-line"><Icon name={toolIcon(call.kind)} /><span>{actWords({ ...call, state: "needs-you" }, words)}</span>{call.target && <code data-part="call/asked">{call.target}</code>}</p>}
      {more && <Fold open={show} id={detail}><div className="du-conversation-asking-detail">{call.input !== undefined && <Part id="call/asked/input"><ToolInput input={call.input} size={scale} /></Part>}
        {listOf(call.output).map((output, n) => <Part id={`call/asked/output/${n}`} key={n}><ToolOutputView output={output} size={scale} /></Part>)}</div></Fold>}
    </div>}
    {onAnswer && <>
      {note !== undefined && refusal && <div className="du-conversation-asking-why"><textarea className="du-conversation-input" rows={2} autoFocus value={note} placeholder={say.why} aria-label={say.why} onChange={event => setNote(event.target.value)}
        onKeyDown={event => {
          if (composing(event)) return;
          if (event.key === "Enter" && !event.shiftKey) { event.preventDefault(); if (!event.repeat) void give(refusal); }
          if (event.key === "Escape") { event.preventDefault(); event.stopPropagation(); setNote(undefined); acts.current?.querySelector<HTMLElement>("button")?.focus(); }
        }} /></div>}
      <Problem>{answer.problem}</Problem>
      <div ref={acts} className="du-conversation-acts" role="group" aria-label={say.choose}>
        {note === undefined ? <>{choices.map((choice, n) => <Button key={choice.id} size="sm" variant={choice === first && risk !== "high" ? "solid" : choice.effect === "refuse" ? "ghost" : "outline"} aria-keyshortcuts={String(n + 1)} busy={answer.busy && picked === choice.id} disabled={answer.busy && picked !== choice.id} onClick={() => void give(choice)} hint={choice.detail}>{choice.label}</Button>)}
          {refusal && <Button size="sm" variant="ghost" disabled={answer.busy} onClick={() => setNote("")}>{say.refuseWhy}</Button>}</>
          : refusal && <><Button size="sm" variant="solid" busy={answer.busy} onClick={() => void give(refusal)}>{refusal.label}</Button><Button size="sm" variant="ghost" disabled={answer.busy} onClick={() => setNote(undefined)}>{words.back}</Button></>}
      </div>
    </>}
  </section>;
}
