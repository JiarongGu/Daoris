/*
  要人决定的时候，它占住输入栏的位置。输入栏没有拆掉，草稿、附件、光标都在，决定完接着写。
  输入框切到整张卡片时，给正在打字的人留出反应时间。已经选中具体选项，就直接响应。
*/
import { Badge } from "../../foundation/Status.tsx";
import { useEffect, useId, useLayoutEffect, useRef, useState, type FocusEvent, type KeyboardEvent, type ReactNode, type Ref } from "react";
import { announce } from "../../foundation/announce.ts";
import { Button, TextButton } from "../../foundation/Button.tsx";
import { Markdown } from "../../documents/article/Article.tsx";
import { useControlled, useNow, useMergedRef } from "../../foundation/hooks.ts";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { isComposing, type RootProps, cx } from "../../foundation/utils.ts";
import { ParticipantMark } from "../../conversation/parts/Person.tsx";
import { clockText, timeOf } from "../core/format.ts";
import type { Handled, Moment, Participant, PermissionAnswer, PermissionChoice, PermissionData, QuestionAnswer, QuestionData } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { useAct } from "./useAct.ts";
import "../styles/catalogue.css";
import "../styles/request.css";

const QUIET = 650;

export interface ComposerSwitchProps extends RootProps {
  /** 有东西要决定时给，空的时候显示输入栏。 */
  request?: ReactNode;
  /** 决定的是哪一件，换了一件会重新接住焦点。 */
  requestKey?: string;
  children: ReactNode;
}

/** 在输入栏与待决定的事之间换。输入栏一直挂着。 */
export function ComposerSwitch({ request, requestKey, children, className, style, ref }: ComposerSwitchProps) {
  const root = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(root, ref);
  const composer = useRef<HTMLDivElement>(null);
  // 之前在写字，或刚才就在这里作了决定：事情办完，焦点回到输入框。
  const typed = useRef(false);
  const asking = !!request;
  useLayoutEffect(() => {
    const node = root.current;
    if (!node) return;
    if (asking) {
      const own = composer.current?.contains(document.activeElement) || document.activeElement === document.body;
      typed.current = !!composer.current?.contains(document.activeElement) || typed.current;
      if (own || node.contains(document.activeElement)) node.querySelector<HTMLElement>("[data-request]")?.focus({ preventScroll: true });
    } else if (typed.current) {
      typed.current = false;
      if (document.activeElement === document.body) composer.current?.querySelector<HTMLElement>("[contenteditable='true']")?.focus({ preventScroll: true });
    }
  }, [asking, requestKey]);
  const near = (event: FocusEvent<HTMLDivElement>) => {
    if (!asking) return;
    if (event.type === "focus") typed.current = true;
    else if (event.relatedTarget && !event.currentTarget.contains(event.relatedTarget as Node)) typed.current = false;
  };
  return <div style={style} ref={outer} className={cx("du-prompt-switcher", className)} onFocus={near} onBlur={near}>{request}<div ref={composer} hidden={asking} inert={asking}>{children}</div></div>;
}

function useQuiet(key: string) {
  const since = useRef(0);
  useEffect(() => { since.current = performance.now(); }, [key]);
  return () => performance.now() - since.current < QUIET;
}

function Choice({ index, label, description, icon, chosen, multiple, busy, disabled, danger, tag, onPress }: {
  index: number; label: string; description?: string | undefined; icon?: IconName | undefined; chosen?: boolean | undefined; multiple?: boolean | undefined; busy?: boolean; disabled?: boolean; danger?: boolean; tag?: string | undefined; onPress: () => void;
}) {
  const role = chosen === undefined ? {} : { role: multiple ? "checkbox" : "radio", "aria-checked": chosen };
  return (
    <button type="button" {...role} data-choice="" data-danger={danger || undefined} aria-disabled={disabled || undefined} aria-busy={busy || undefined} className="du-prompt-choice" onClick={() => { if (!disabled) onPress(); }}>
      <kbd aria-hidden="true">{busy ? <Spinner size="xs" /> : chosen ? <Icon name="check" size="sm" /> : index < 10 ? index : ""}</kbd>
      <span><span>{label}{tag && <Badge size="sm" tone="accent">{tag}</Badge>}</span>{description && <small>{description}</small>}</span>
      {icon && <Icon name={icon} size="md" />}
    </button>
  );
}

/** 上下键走选项，数字键直接选。正在写字时都不管。 */
function choiceKeys(event: KeyboardEvent<HTMLElement>, quiet: () => boolean) {
  if (isComposing(event) || event.ctrlKey || event.metaKey || event.altKey || (event.target as HTMLElement).closest("input,textarea,[contenteditable='true']")) return;
  const items = [...event.currentTarget.querySelectorAll<HTMLElement>("[data-choice]")];
  const at = items.indexOf(document.activeElement as HTMLElement);
  if (event.key === "ArrowDown" || event.key === "ArrowUp") {
    event.preventDefault();
    items[at < 0 ? (event.key === "ArrowDown" ? 0 : items.length - 1) : (at + (event.key === "ArrowDown" ? 1 : -1) + items.length) % items.length]?.focus();
  } else if (/^[1-9]$/.test(event.key) && items[Number(event.key) - 1]) {
    event.preventDefault();
    if (event.repeat || (event.target === event.currentTarget && quiet())) return;
    items[Number(event.key) - 1]!.focus();
    items[Number(event.key) - 1]!.click();
  }
}

/** 一张卡片里有 `RequestChoices` 时，把它给 `RequestCard` 的 `onKeyDown`。`key` 是在等的哪一件，刚换了一件时先不理会数字键。 */
export function useChoiceKeys(key: string) {
  const quiet = useQuiet(key);
  return (event: KeyboardEvent<HTMLElement>) => choiceKeys(event, quiet);
}

export interface RequestCardProps extends Pick<RootProps, "className" | "style"> {
  from: Participant;
  title: string;
  /** 标题上面的小字。不写就是「某某请你决定」。 */
  start?: ReactNode;
  /** 属于哪件事、从这里回到哪里，接在小字后面。 */
  about?: ReactNode;
  /** 后面还有几件。 */
  waiting?: number | undefined;
  deadline?: Moment | undefined;
  risky?: boolean;
  children?: ReactNode;
  ref?: Ref<HTMLElement>;
  onKeyDown?: (event: KeyboardEvent<HTMLElement>) => void;
}

/** 等人决定的一件事：谁、什么事、还有多久。依据、选项和写回复的地方放在里面。 */
export function RequestCard({ from, title, start, about, waiting, deadline, risky, children, ref, onKeyDown, className, style }: RequestCardProps) {
  const words = usePromptWords(), id = useId();
  const until = deadline === undefined ? undefined : timeOf(deadline);
  const now = useNow(until === undefined ? 0 : 1000);
  return (
    <section style={style} ref={ref} data-request="" tabIndex={-1} aria-labelledby={id} className={cx("du-prompt-request", className)} data-risk={risky ? "high" : undefined} onKeyDown={onKeyDown}>
      <header>
        <ParticipantMark who={from} size="sm" />
        <div><small>{start ?? words.request.from(from.name)}{waiting ? ` · ${words.request.waiting(waiting)}` : ""}{about && <> · {about}</>}</small><h3 id={id} data-part="title">{title}</h3></div>
        {risky && <Badge tone="danger" icon="warning">{words.request.risk}</Badge>}
        {until !== undefined && until > now && <time>{words.request.expires(clockText(until - now))}</time>}
      </header>
      {children}
    </section>
  );
}

export interface RequestChoicesProps extends RootProps {
  /** 这组选项答的是什么，读屏时念。 */
  label: string;
  choices: readonly { id: string; label: string; description?: string | undefined; recommended?: boolean | undefined; disabled?: boolean | undefined }[];
  /** 答复已经交出、还没有结果，或现在送不出去。 */
  disabled?: boolean;
  onSelect: (id: string) => void;
}

/** 放在 RequestCard 里的一组选项，按一下就是答复。按键由卡片的 `useChoiceKeys` 接。 */
export function RequestChoices({ label, choices, disabled, onSelect, className, style, ref }: RequestChoicesProps) {
  const words = usePromptWords();
  return <div style={style} ref={ref} className={cx("du-prompt-choices", className)} role="group" aria-label={label}>
    {choices.map((choice, i) => <Choice key={choice.id} index={i + 1} label={choice.label} description={choice.description} tag={choice.recommended ? words.request.recommended : undefined} disabled={disabled || choice.disabled || false}
      onPress={() => onSelect(choice.id)} />)}
  </div>;
}

const kinds: Record<NonNullable<PermissionData["call"]>["kind"], IconName> = { read: "file", edit: "edit", create: "filePlus", delete: "trash", command: "terminal", search: "search", web: "globe", agent: "agent", tool: "tool" };

export interface PermissionRequestProps extends RootProps<HTMLElement> {
  permission: PermissionData;
  /** 不给就只看，没有选项。 */
  onAnswer?: ((answer: PermissionAnswer) => Handled) | undefined;
  /** 后面还有几件。 */
  waiting?: number;
  /** 作决定要看的：发出去的内容、当时的画面、要核对的一句。一直露着。 */
  children?: ReactNode;
  /** 还有没核对的，先不能允许，别的照样能选。 */
  held?: boolean | undefined;
  /** 完整内容：改动对比、长命令。先收着，按一下看。 */
  details?: ReactNode;
  open?: boolean | undefined;
  onOpenChange?: ((open: boolean) => void) | undefined;
  /** 说明由应用留着时给，这件事暂时收起再回来，写了一半的话还在。 */
  note?: string;
  onNoteChange?: (note: string) => void;
  /** 属于哪件事、从这里回到哪里。 */
  about?: ReactNode;
  /** 已经选了、结果还没回来的那一项，由应用记着时给。有了它，别的选项都先锁住，免得同一件事答两次。 */
  answering?: string | undefined;
  /** 后面有一个收起来的输入栏。单独放在列表或对话里时没有，给 false，也不抢着念。 */
  overComposer?: boolean;
  /** 那个输入栏里有写了一半的话，说一声它还在。 */
  drafted?: boolean | undefined;
}

export function PermissionRequest({ permission, onAnswer, waiting, children, held, details, open: shown, onOpenChange, note: given, onNoteChange, about, answering, overComposer = true, drafted, ref, className, style }: PermissionRequestProps) {
  const words = usePromptWords();
  const { from, title, reason, call, risk, warning, deadline } = permission;
  const [own, setOwn] = useState("");
  const note = given ?? own;
  const setNote = (next: string) => { setOwn(next); onNoteChange?.(next); };
  const [open, setOpen] = useControlled(shown, false, onOpenChange);
  const { pending: pressed, error, run } = useAct();
  const pending = pressed || (answering ?? "");
  const keys = useChoiceKeys(permission.id);
  useEffect(() => { if (overComposer) announce(`${words.request.from(from.name)}：${title}`, "assertive"); }, [permission.id]);
  const choices: readonly PermissionChoice[] = permission.choices ?? [
    { id: "once", label: words.request.once, effect: "allow" }, { id: "session", label: words.request.always, effect: "allow" }, { id: "refuse", label: words.request.refuse, effect: "refuse" },
  ];
  const answer = (choice: PermissionChoice) => pending || !onAnswer ? undefined : run(choice.id, () => onAnswer({ choice: choice.id, effect: choice.effect, ...(note.trim() ? { note: note.trim() } : {}) }));
  const refusal = choices.find(choice => choice.effect === "refuse");
  const target = call?.target ?? (typeof call?.input === "string" ? call.input : undefined);
  return (
    <RequestCard className={className} style={style} ref={ref} from={from} title={title} about={about} waiting={waiting} deadline={deadline} risky={risk === "high"} onKeyDown={keys}>
      {reason && <p data-part="reason">{reason}</p>}
      {target && <div className="du-prompt-request-target">{call && <Icon name={kinds[call.kind]} size="md" />}<code tabIndex={0} data-part="call/asked">{target}</code></div>}
      {risk === "high" && warning && <p className="du-prompt-request-warning" data-part="warning">{warning}</p>}
      {children}
      {details && <><TextButton tone="neutral" end={open ? "chevronUp" : "chevronDown"} aria-expanded={open} onClick={() => setOpen(!open)} className="du-prompt-link">{open ? words.collapse : words.request.details}</TextButton>{open && <div className="du-prompt-request-details" tabIndex={0}>{details}</div>}</>}
      {onAnswer && <div className="du-prompt-choices" role="group" aria-label={title}>
        {choices.map((choice, i) => <Choice key={choice.id} index={i + 1} label={choice.label} description={choice.description} danger={choice.effect === "allow" && risk === "high"} busy={pending === choice.id} disabled={pending !== "" || !!held && choice.effect === "allow"} onPress={() => answer(choice)} />)}
      </div>}
      {onAnswer && refusal && (
        <label className="du-prompt-request-note"><Icon name="chat" size="sm" />
          <input type="text" value={note} placeholder={words.request.note} aria-label={words.request.note} onChange={event => setNote(event.target.value)}
            onKeyDown={event => { if (event.key === "Enter" && !isComposing(event) && note.trim()) { event.preventDefault(); answer(refusal); } }} />
          {note.trim() && <TextButton tone="neutral" onClick={() => answer(refusal)} className="du-prompt-link">{refusal.label}<kbd>↵</kbd></TextButton>}
        </label>
      )}
      {onAnswer && <footer>{error ? <span role="alert">{error}</span> : <span data-keys="">{words.request.keys}</span>}{drafted && <span>{words.request.draftKept}</span>}</footer>}
    </RequestCard>
  );
}

export interface QuestionRequestProps extends RootProps<HTMLElement> {
  /** 可以一次问几题，一题一屏。 */
  questions: readonly QuestionData[];
  /** 不给就只看。 */
  onSubmit?: ((answers: Record<string, QuestionAnswer>) => Handled) | undefined;
  /** 答到哪了由应用留着时给，按题目的编号，这件事暂时收起再回来，写了一半的还在。 */
  answers?: Record<string, QuestionAnswer> | undefined;
  onAnswersChange?: ((answers: Record<string, QuestionAnswer>) => void) | undefined;
  /** 怎样画题目下面的说明，例如里面的链接交给谁。不给就按 Markdown 画。 */
  renderDetail?: ((detail: string) => ReactNode) | undefined;
  /** 同 `PermissionRequest`。 */
  overComposer?: boolean;
}

const none: QuestionAnswer = { options: [] };
const answered = (answer: QuestionAnswer | undefined) => !!answer && (answer.delegated || answer.options.length > 0 || !!answer.text?.trim());

export function QuestionRequest({ questions, onSubmit, answers: given, onAnswersChange, renderDetail = (detail) => <Markdown measure="full" pictures="ask" text={detail} />, overComposer = true, ref, className, style }: QuestionRequestProps) {
  const words = usePromptWords();
  const [step, setStep] = useState(0);
  const [answers, setAnswers] = useControlled<Record<string, QuestionAnswer>>(given, {}, onAnswersChange);
  const { pending, error, run } = useAct();
  const at = Math.min(step, questions.length - 1);
  const question = questions[at];
  const keys = useChoiceKeys(questions[0]?.id ?? "");
  const root = useRef<HTMLElement>(null);
  const outer = useMergedRef(root, ref);
  const turned = useRef(false);
  useEffect(() => { if (question && overComposer) announce(`${words.request.from(question.from.name)}：${question.title}`, "assertive"); }, [question?.id]);
  useLayoutEffect(() => { if (turned.current) { turned.current = false; root.current?.focus({ preventScroll: true }); } }, [at]);
  if (!question) return null;
  const answer = answers[question.id] ?? none;
  const last = at === questions.length - 1;
  const set = (next: QuestionAnswer) => { const all = { ...answers, [question.id]: next }; setAnswers(all); return all; };
  const go = (to: number) => { turned.current = true; setStep(to); };
  const submit = (all: Record<string, QuestionAnswer>) => {
    const missing = questions.findIndex(item => !answered(all[item.id]));
    if (missing >= 0 || !onSubmit) { if (missing >= 0) go(missing); return; }
    run("submit", () => onSubmit(all));
  };
  const forward = (all = answers) => { if (last) submit(all); else go(at + 1); };
  const pick = (option: string) => {
    if (question.multiple) { const { delegated: _, ...rest } = answer; set({ ...rest, options: answer.options.includes(option) ? answer.options.filter(item => item !== option) : [...answer.options, option] }); return; }
    // 单选选了就往下走，只有一题时要自己按提交，免得点错收不回来。
    const all = set({ options: [option] });
    if (!last) forward(all);
  };
  const allDone = questions.every(item => answered(answers[item.id]));
  return (
    <RequestCard className={className} style={style} ref={outer} from={question.from} title={question.title} onKeyDown={keys}>
      {question.description && <div className="du-prompt-request-detail">{renderDetail(question.description)}</div>}
      <div className="du-prompt-choices" role={question.multiple ? "group" : "radiogroup"} aria-label={question.title}>
        {question.options.map((option, i) => <Choice key={option.id} index={i + 1} label={option.label} description={option.disabled ?? option.description} disabled={!!option.disabled || pending !== "" || !onSubmit} chosen={answer.options.includes(option.id)} multiple={question.multiple} tag={option.recommended ? words.request.recommended : undefined} onPress={() => pick(option.id)} />)}
        {question.delegable && <Choice index={question.options.length + 1} label={words.request.decide} disabled={pending !== "" || !onSubmit} chosen={!!answer.delegated} multiple={question.multiple} onPress={() => { const all = set({ options: [], delegated: true }); if (!last) forward(all); }} />}
      </div>
      {onSubmit && question.open && (
        <label className="du-prompt-request-note"><Icon name="edit" size="sm" />
          <input type="text" value={answer.text ?? ""} placeholder={words.request.ownPlaceholder} aria-label={words.request.own}
            onChange={event => { const { delegated: _, ...rest } = answer; set({ ...rest, options: question.multiple ? answer.options : [], text: event.target.value }); }}
            onKeyDown={event => { if (event.key === "Enter" && !isComposing(event) && answered(answer)) { event.preventDefault(); forward(); } }} />
        </label>
      )}
      {onSubmit && <footer>
        <span>{error ? <span role="alert">{error}</span> : question.multiple ? words.request.many : <span data-keys="">{words.request.keys}</span>}</span>
        <div>
          {questions.length > 1 && <><span className="du-prompt-request-step">{words.request.step(at + 1, questions.length)}</span>{at > 0 && <Button size="sm" variant="ghost" onClick={() => go(at - 1)}>{words.request.previous}</Button>}</>}
          {last ? <Button size="sm" variant="solid" busy={pending !== ""} disabled={!allDone && questions.length === 1} onClick={() => submit(answers)}>{words.request.submit}</Button>
            : <Button size="sm" variant="solid" disabled={!answered(answer)} onClick={() => forward()}>{words.request.next}</Button>}
        </div>
      </footer>}
    </RequestCard>
  );
}
