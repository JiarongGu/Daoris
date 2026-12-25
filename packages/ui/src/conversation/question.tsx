// A question only the person can answer. One press or one line settles it, and it can be left to the agent.
import { Area } from "../foundation/input.tsx";
import { useId, useRef, useState, type KeyboardEvent } from "react";
import { Icon } from "../foundation/icon.tsx";
import { Badge } from "../foundation/status.tsx";
import { Button } from "../foundation/button.tsx";
import { composing, useAction, useSize } from "./core/hooks";
import { Problem } from "./parts/bar";
import { StateMark } from "./parts/mark";
import { ParticipantName } from "./parts/person";
import { Prose } from "./prose";
import { useWords } from "./provider";
import type { ConversationHandlers, ConversationSize, Handled, QuestionAnswer, QuestionData } from "./types";
import "./base.css";
import "./asking.css";

export interface QuestionCardProps {
  question: QuestionData;
  onAnswer?: (answer: QuestionAnswer) => Handled;
  onLink?: ConversationHandlers["onLink"];
  size?: ConversationSize;
}

const own = "\0own";

export function QuestionCard({ question, onAnswer, onLink, size }: QuestionCardProps) {
  const words = useWords(), scale = useSize(size), say = words.question, { id, title, detail, options, multiple, open, delegable, state, from, answer: given } = question;
  const [picked, setPicked] = useState<string[]>([]), [text, setText] = useState(""), [need, setNeed] = useState(false), [left, setLeft] = useState(false), answer = useAction(onAnswer), name = useId(), heading = useId(), field = useRef<HTMLTextAreaElement>(null);

  if (state !== "waiting") {
    const said = given && [...options.filter(option => given.options.includes(option.id)).map(option => option.label), ...given.text ? [given.text] : []];
    return <div className="du-conversation du-conversation-settled" data-size={scale}><StateMark state={state === "answered" ? "done" : "stopped"} size="md" />
      <p><span>{state === "withdrawn" ? say.withdrawn : given?.delegated ? say.delegated : say.answered}</span><span data-part="title">{title}</span>{said && said.length > 0 && <b data-part="answer">{words.list(said)}</b>}</p></div>;
  }

  const withOwn = open && options.length > 0, writes = open && (!options.length || picked.includes(own));
  const choose = (option: string) => {
    setNeed(false);
    answer.clear();
    setPicked(multiple ? picked.includes(option) ? picked.filter(one => one !== option) : [...picked, option] : [option]);
    if (option === own) requestAnimationFrame(() => field.current?.focus());
  };
  const send = () => {
    const chosen = picked.filter(one => one !== own), words = writes ? text.trim() : "";
    if (!chosen.length && !words) { setNeed(true); if (writes) field.current?.focus(); return; }
    setLeft(false);
    void answer.run({ options: chosen, text: words || undefined });
  };
  const keyed = (event: KeyboardEvent) => {
    if (composing(event)) return;
    const typing = event.target instanceof HTMLTextAreaElement;
    if (event.key === "Enter" && (event.ctrlKey || event.metaKey || typing && !event.shiftKey || event.target instanceof HTMLInputElement)) { event.preventDefault(); event.stopPropagation(); if (!event.repeat) send(); return; }
    if (typing || event.ctrlKey || event.metaKey || event.altKey) { if (typing) event.stopPropagation(); return; }
    const option = options[Number(event.key) - 1];
    if (option && !option.disabled) { event.preventDefault(); choose(option.id); }
    else if (/^Arrow/.test(event.key)) event.stopPropagation();
  };
  const row = (option: { id: string; label: string; detail?: string; recommended?: boolean; disabled?: string }, n: number) => <label key={option.id} className="du-conversation-option" data-picked={picked.includes(option.id) || undefined} data-disabled={option.disabled ? true : undefined} title={option.disabled}>
    <input type={multiple ? "checkbox" : "radio"} name={name} checked={picked.includes(option.id)} disabled={!onAnswer || !!option.disabled || answer.busy} onChange={() => choose(option.id)} />
    <span className="du-conversation-option-mark" data-many={multiple || undefined}>{multiple && <Icon name="check" size="xs" />}</span>
    <span className="du-conversation-option-words" data-part={`option/${option.id}`}><span>{option.label}{option.recommended && <Badge tone="accent">{say.recommended}</Badge>}</span>{(option.detail || option.disabled) && <small>{option.disabled ?? option.detail}</small>}</span>
    {n < 9 && option.id !== own && <kbd aria-hidden="true">{n + 1}</kbd>}
  </label>;

  return <section className="du-conversation du-conversation-card du-conversation-asking" data-waits data-question={id} data-size={scale} aria-labelledby={heading} onKeyDown={keyed}>
    <header><Badge tone="warning" icon={<StateMark state="needs-you" size="xs" />}>{say.waiting}</Badge><ParticipantName who={from} model={false} /></header>
    <h4 id={heading} data-part="title">{title}</h4>
    {detail && <Prose part="detail" text={detail} onLink={onLink} size={scale} />}
    {options.length > 0 && <div className="du-conversation-options" role={multiple ? "group" : "radiogroup"} aria-labelledby={heading}>{options.map(row)}{withOwn && row({ id: own, label: say.own }, 9)}</div>}
    {writes && <Area size="sm" ref={field} minRows={2} value={text} readOnly={answer.busy} placeholder={say.ownHint} aria-label={say.own} onChange={next => { setText(next); setNeed(false); }} />}
    {need && <Problem>{say.need}</Problem>}
    <Problem>{answer.problem}</Problem>
    {onAnswer && <div className="du-conversation-acts"><Button size="sm" variant="solid" busy={answer.busy && !left} disabled={answer.busy && left} onClick={send}>{say.submit}</Button>
      {delegable && <Button size="sm" variant="ghost" busy={answer.busy && left} disabled={answer.busy && !left} onClick={() => { setLeft(true); void answer.run({ options: [], delegated: true }); }}>{say.delegate}</Button>}{multiple && <small>{say.many}</small>}</div>}
  </section>;
}
