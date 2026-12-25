import { useRef, useState } from "react";
import { announce } from "../../foundation/announce.ts";
import { Button, IconButton } from "../../foundation/button.tsx";
import { useControlled } from "../../foundation/hooks.ts";
import { Icon, renderIcon, type IconSource } from "../../foundation/icon.tsx";
import { cx, isComposing } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import type { Awaitable, RootProps } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { Fold, Section } from "../parts/basics.tsx";
import type { ResearchDepth } from "./types.ts";
import "../parts/parts.css";
import "../projects/projects.css";
import { ChoiceMenu } from "../../navigation/overlay/MenuButton.tsx";
import { Checkbox, RadioGroup } from "../../forms/choice/Choice.tsx";
import { Area, Input } from "../../foundation/input.tsx";
import { Field } from "../../forms/field/Field.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import "./research.css";

export interface ResearchPlace { id: string; label: string; description?: string; icon?: IconSource; /** 用不了的原因，例如没连接。 */ blocked?: string }
export type ResearchSince = "any" | "year" | "month" | "week";

export interface ResearchRequest {
  question: string;
  depth: ResearchDepth;
  places: string[];
  since: ResearchSince;
  only: string[];
  avoid: string[];
}

export interface ResearchSetupProps extends RootProps {
  /** 能去哪里找：网上、项目知识、已接的连接器。 */
  places: readonly ResearchPlace[];
  value?: ResearchRequest;
  defaultValue?: Partial<ResearchRequest>;
  onChange?: (value: ResearchRequest) => void;
  onStart: (request: ResearchRequest) => Awaitable;
  /** 各档大约要多久，由宿主按实际情况给。 */
  estimates?: Partial<Record<ResearchDepth, string>>;
}

const sites = (text: string) => text.split(/[\s,，;；、]+/u).map((each) => each.trim().replace(/^https?:\/\//u, "").replace(/\/.*$/u, "").toLowerCase()).filter(Boolean);
const badSite = (list: readonly string[]) => list.find((each) => !/^(?:[\p{L}\p{N}-]+\.)+[\p{L}\p{N}-]{2,}$/u.test(each));

/** 开始一次研究：问题、查多深、去哪里找，以及只看或不看哪些网站。 */
export function ResearchSetup({ places, value, defaultValue, onChange, onStart, estimates = {}, className, id }: ResearchSetupProps) {
  const { research: w, common } = useContextWords();
  const [request, setRequest] = useControlled<ResearchRequest>(value, { question: "", depth: "standard", places: places.filter((place) => !place.blocked).map((place) => place.id), since: "any", only: [], avoid: [], ...defaultValue }, onChange);
  const [text, setText] = useState({ only: request.only.join(" "), avoid: request.avoid.join(" ") });
  const [tried, setTried] = useState(false);
  const task = useTask();
  const set = (change: Partial<ResearchRequest>) => setRequest({ ...request, ...change });
  const wrong = badSite([...request.only, ...request.avoid]);
  const start = () => {
    setTried(true);
    if (request.question.trim() && request.places.length > 0 && !wrong) void task.run(() => onStart({ ...request, question: request.question.trim() }));
  };
  return (
    <form id={id} noValidate className={cx("du-context", "du-context-section", "du-context-stack-loose", className)} onSubmit={(event) => { event.preventDefault(); event.stopPropagation(); start(); }}
      onKeyDown={(event) => { if (event.key === "Enter" && (event.ctrlKey || event.metaKey) && !isComposing(event)) { event.preventDefault(); start(); } }}>
      <Field label={w.ask} error={tried && !request.question.trim() && common.required}>{(field) => <Area {...field} minRows={3} maxRows={10} value={request.question} placeholder={w.askPlaceholder} onChange={(next) => set({ question: next })} />}</Field>
      <div className="du-context-field"><div className="du-context-field-top"><span>{w.depth}</span></div>
        <RadioGroup layout="cards" size="sm" aria-label={w.depth} columns={3} value={request.depth} onChange={(depth) => set({ depth })} options={(["quick", "standard", "deep"] as const).map((each) => ({ value: each, label: w.depths[each], description: <>{w.depthHints[each]}{estimates[each] && <span className="du-context-block du-context-faint">{estimates[each]}</span>}</> }))} />
      </div>
      <fieldset className="du-context-places">
        <legend>{w.sources}</legend>
        {places.map((place) => (
          <Checkbox key={place.id} size="sm" disabledReason={place.blocked} description={place.description} label={<>{place.icon && <span className="du-context-faint">{renderIcon(place.icon, "md")}</span>} {place.label}</>} checked={!place.blocked && request.places.includes(place.id)} onChange={(on) => set({ places: on ? [...request.places, place.id] : request.places.filter((each) => each !== place.id) })} />
        ))}
        {tried && request.places.length === 0 && <p role="alert" className="du-context-field-error"><Icon name="alert" size="sm" />{w.noSource}</p>}
      </fieldset>
      <Fold summary={w.more} open={request.since !== "any" || request.only.length + request.avoid.length > 0 || undefined}>
        <div className="du-context-stack">
          <div className="du-context-row du-context-wrap"><span className="du-context-small">{w.since}</span><ChoiceMenu label={w.since} value={request.since} onChange={(since) => set({ since })} options={(["any", "year", "month", "week"] as const).map((each) => ({ value: each, label: w.sinceOptions[each] }))} /></div>
          {(["only", "avoid"] as const).map((key) => <Field key={key} label={w[key]} optional error={badSite(request[key]) && w.badSite(badSite(request[key])!)}>{(field) => <Input {...field} value={text[key]} placeholder={w.sitesPlaceholder} spellCheck={false} onChange={(next) => setText({ ...text, [key]: next })} onBlur={() => set({ [key]: sites(text[key]) })} />}</Field>)}
        </div>
      </Fold>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <div className="du-context-actions du-context-end"><Button type="submit" variant="solid" icon="search" busy={task.pending} shortcut="mod+enter">{w.start}</Button></div>
    </form>
  );
}

export interface ResearchQuestion { id: string; text: string; options?: readonly string[]; /** 可以选几个。 */ many?: boolean }

export interface ResearchQuestionsProps extends RootProps {
  questions: readonly ResearchQuestion[];
  /** 没答的不会出现在结果里。 */
  onAnswer: (answers: Record<string, string[]>) => Awaitable;
  onSkip?: () => Awaitable;
}

/** 开始之前问清楚。每题点一下就能答，也可以自己写，或者全部跳过。 */
export function ResearchQuestions({ questions: list, onAnswer, onSkip, className, id }: ResearchQuestionsProps) {
  const { questions: w } = useContextWords();
  const [answers, setAnswers] = useState<Record<string, string[]>>({});
  const [own, setOwn] = useState<Record<string, string>>({});
  const task = useTask();
  const all = Object.fromEntries(list.flatMap((question) => {
    const written = own[question.id]?.trim();
    const picked = [...(answers[question.id] ?? []), ...(written ? [written] : [])];
    return picked.length ? [[question.id, picked]] : [];
  }));
  const done = Object.keys(all).length;
  return (
    <Section id={id} className={className} title={w.title} description={w.hint}>
      <ol className="du-context-questions">
        {list.map((question) => {
          const picked = answers[question.id] ?? [];
          return (
            <li key={question.id}>
              <p className="du-context-strong">{question.text}</p>
              <div className="du-context-actions" role="group" aria-label={question.text}>
                {question.options?.map((option) => {
                  const on = picked.includes(option);
                  return <Button key={option} size="sm" aria-pressed={on} icon={on ? "check" : undefined} onClick={() => { setAnswers({ ...answers, [question.id]: on ? picked.filter((each) => each !== option) : question.many ? [...picked, option] : [option] }); if (!question.many) setOwn({ ...own, [question.id]: "" }); }}>{option}</Button>;
                })}
                <Input className="du-context-own" aria-label={`${question.text}，${w.own}`} placeholder={question.options?.length ? w.own : w.ownPlaceholder} value={own[question.id] ?? ""} onChange={(next) => { setOwn({ ...own, [question.id]: next }); if (!question.many && next) setAnswers({ ...answers, [question.id]: [] }); }} />
              </div>
            </li>
          );
        })}
      </ol>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <div className="du-context-actions"><span className="du-context-note du-context-grow">{w.answered(done, list.length)}</span>{onSkip && <Button variant="ghost" action={() => task.run(onSkip)}>{w.skip}</Button>}<Button variant="solid" disabled={done === 0} action={() => task.run(() => onAnswer(all))}>{w.go}</Button></div>
    </Section>
  );
}

export interface PlanStep { id: string; text: string }

export interface ResearchPlanEditorProps extends RootProps {
  steps: readonly PlanStep[];
  onChange: (steps: PlanStep[]) => void;
  onStart?: () => Awaitable;
  /** 新的一步用什么 id。默认用随机值。 */
  createId?: () => string;
}

/** 研究计划。直接改字，回车加一步，空行退格删掉；拖动或在把手上按方向键换顺序。 */
export function ResearchPlanEditor({ steps, onChange, onStart, createId = () => crypto.randomUUID(), className, id }: ResearchPlanEditorProps) {
  const { plan: w } = useContextWords();
  const list = useRef<HTMLOListElement>(null);
  const [drag, setDrag] = useState<{ id: string; to: number }>();
  const task = useTask();
  const real = steps.filter((step) => step.text.trim());
  const focus = (at: number, what: "input" | "button") => requestAnimationFrame(() => list.current?.children[at]?.querySelector<HTMLElement>(what === "input" ? "textarea" : ".du-context-grip")?.focus());
  const move = (from: number, to: number) => {
    if (to < 0 || to >= steps.length || from === to) return;
    const next = [...steps];
    const [step] = next.splice(from, 1);
    if (!step) return;
    next.splice(to, 0, step);
    onChange(next);
    announce(w.moved(step.text, to + 1));
  };
  const insert = (at: number) => { const next = [...steps]; next.splice(at, 0, { id: createId(), text: "" }); onChange(next); focus(at, "input"); };
  const remove = (at: number) => { onChange(steps.filter((_, index) => index !== at)); focus(Math.max(0, at - 1), "input"); };
  return (
    <Section id={id} className={className} title={w.title} description={w.hint}>
      <ol ref={list} className="du-context-plan">
        {steps.map((step, at) => (
          <li key={step.id} data-moving={drag?.id === step.id || undefined} data-drop={(drag && drag.to === at && drag.id !== step.id) || undefined}>
            <button type="button" className="du-context-grip" aria-label={w.drag(step.text, at + 1, steps.length)}
              onKeyDown={(event) => { const by = event.key === "ArrowUp" ? -1 : event.key === "ArrowDown" ? 1 : 0; if (by) { event.preventDefault(); move(at, at + by); focus(at + by, "button"); } }}
              onPointerDown={(event) => { if (event.button === 0) { event.currentTarget.setPointerCapture(event.pointerId); setDrag({ id: step.id, to: at }); } }}
              onPointerMove={(event) => {
                if (drag?.id !== step.id || !list.current) return;
                const rows = [...list.current.children].map((row) => row.getBoundingClientRect());
                const over = rows.findIndex((row) => event.clientY < row.bottom);
                const to = over < 0 ? rows.length - 1 : over;
                if (to !== drag.to) setDrag({ ...drag, to });
              }}
              onPointerUp={() => { if (drag) move(at, drag.to); setDrag(undefined); }} onPointerCancel={() => setDrag(undefined)} onLostPointerCapture={() => setDrag(undefined)}>
              <Icon name="drag" size="md" />
            </button>
            <span className="du-context-plan-no" aria-hidden="true">{at + 1}</span>
            <Area bare aria-label={`${w.title} ${at + 1}`} minRows={1} maxRows={5} value={step.text} placeholder={w.placeholder} onChange={(next) => onChange(steps.map((each) => (each.id === step.id ? { ...each, text: next.replaceAll("\n", " ") } : each)))}
              onKeyDown={(event) => {
                if (isComposing(event)) return;
                if (event.key === "Enter" && !event.ctrlKey && !event.metaKey) { event.preventDefault(); if (step.text.trim()) insert(at + 1); }
                if (event.key === "Backspace" && !step.text && steps.length > 1) { event.preventDefault(); remove(at); }
                if (event.altKey && (event.key === "ArrowUp" || event.key === "ArrowDown")) { event.preventDefault(); const to = at + (event.key === "ArrowUp" ? -1 : 1); move(at, to); if (to >= 0 && to < steps.length) focus(to, "input"); }
              }} />
            <IconButton size="xs" icon="close" label={w.remove(step.text || String(at + 1))} onClick={() => remove(at)} />
          </li>
        ))}
      </ol>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <div className="du-context-actions"><Button size="sm" variant="ghost" icon="plus" onClick={() => insert(steps.length)}>{w.add}</Button><span className="du-context-grow" />{onStart && <Button variant="solid" disabledReason={real.length === 0 ? w.empty : undefined} action={() => task.run(onStart)}>{w.start}</Button>}</div>
    </Section>
  );
}
