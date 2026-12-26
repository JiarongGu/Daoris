/*
  输入栏的骨架：草稿、能不能发、怎么发、文件怎么进来。里面放什么由使用者决定。
  它不存任何东西。交出去之后，onSubmit 没有拒绝就清空草稿；拒绝了，字一个不少地留着。
*/
import { createContext, use, useCallback, useEffect, useMemo, useRef, useState, type ComponentPropsWithRef, type ReactNode, type Ref } from "react";
import { useFileDrop } from "../../files/drop.ts";
import { useFilePick } from "../../files/pick.tsx";
import { announce } from "../../foundation/announce.ts";
import { useLatest, useMedia } from "../../foundation/hooks.ts";
import { Icon } from "../../foundation/Icon.tsx";
import { chain, cx, isApple, mergeRefs, type RootProps } from "../../foundation/utils.ts";
import { draftLength, draftOf, draftText, emptyDraft, isBlank, isToken, sliceDraft, trimDraft } from "../core/draft.ts";
import { PromptEditor, type PromptEditorHandle, type PromptEditorProps } from "../editor/PromptEditor.tsx";
import type { ComposerActivity, DraftMeta, DraftPoint, DraftReason, Handled, PromptAttachment, PromptDraft, PromptMode, PromptQuote, PromptSubmission, SendHow } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { ComposerContext, useComposer, type ComposerValue, type ComposerVariant, type FilesVia, type SendKey } from "./context.ts";
import "../styles/composer.css";

export interface ComposerProps {
  draft?: PromptDraft;
  defaultDraft?: string | PromptDraft;
  /** 受控时要在同一次事件里更新，不能等一会儿再给回来。 */
  onDraftChange?: (draft: PromptDraft, meta: DraftMeta) => void;
  activity?: ComposerActivity;
  attachments?: readonly PromptAttachment[];
  quotes?: readonly PromptQuote[];
  /**
   * 交出去。返回 false、抛错或 Promise 失败都算没有收下，草稿留着，错误的话显示在下面。
   * 返回 Promise 时，完成之前草稿不能改；想马上接着写就别返回它，用队列与送达状态表示进展。
   * 附件与引用由应用自己清。
   */
  onSubmit: (submission: PromptSubmission) => Handled;
  onStop?: () => Handled;
  onFiles?: (files: File[], via: FilesVia, transfer?: DataTransfer) => void;
  /** 对方正忙时按下发送，默认排在后面。 */
  whileRunning?: Exclude<SendHow, "send">;
  /** 对方正忙时按主修饰键加回车，默认中途告诉。 */
  alternate?: Exclude<SendHow, "send">;
  sendKey?: SendKey;
  /** 编辑器有焦点时按 Esc 停下对方，默认可以。 */
  escapeStops?: boolean;
  /** 字数上限。只提醒并拦住发送，不截断。 */
  limit?: number;
  modes?: readonly PromptMode[];
  mode?: string | null;
  onModeChange?: (mode: string | null) => void;
  /** 应用自己的不能发送的原因：没选模型、没有账号。 */
  blocked?: string | undefined;
  disabled?: boolean;
  variant?: ComposerVariant;
  /** 拿到编辑器，用来放焦点、插入文字。 */
  editorRef?: Ref<PromptEditorHandle>;
  className?: string;
  label?: string;
  children: ReactNode;
}

const EditorRef = createContext<Ref<PromptEditorHandle>>(null);
const nothing: readonly never[] = [];
const wide: Record<string, string> = { "!": "！", "#": "＃" };

const said = (reason: unknown, fallback: string) => reason instanceof Error && reason.message ? reason.message : typeof reason === "string" && reason ? reason : fallback;

export function Composer({
  draft: given, defaultDraft, onDraftChange, activity = "idle", attachments = nothing, quotes = nothing, onSubmit, onStop, onFiles,
  whileRunning = "queue", alternate = "steer", sendKey = "enter", escapeStops = true, limit, modes = nothing, mode: givenMode, onModeChange, blocked: refused, disabled = false,
  variant = "dock", editorRef, className, label, children,
}: ComposerProps) {
  const words = usePromptWords();
  const [own, setOwn] = useState(() => draftOf(defaultDraft));
  const draft = given ?? own;
  const [ownMode, setOwnMode] = useState<string | null>(null);
  const modeId = givenMode === undefined ? ownMode : givenMode;
  const mode = modes.find(item => item.id === modeId);
  const [sending, setSending] = useState(false);
  const [failure, setProblem] = useState("");
  // 按过发送却发不出去：把原因说出来。原因没了，提示跟着消失。
  const [stuck, setStuck] = useState(false);
  const mounted = useRef(true);
  useEffect(() => { mounted.current = true; return () => { mounted.current = false; }; }, []);
  const editor = useRef<PromptEditorHandle>(null);
  const box = useRef<HTMLDivElement>(null);
  const keys = useRef(new Map<string, () => void>());

  const reportMode = useLatest(onModeChange);
  const setMode = useCallback((id: string | null) => { setOwnMode(id); reportMode(id); }, [reportMode]);
  const report = useLatest(onDraftChange);
  const setDraft = useLatest((input: string | PromptDraft, reason: DraftReason = "outside", from?: DraftPoint) => {
    let next = draftOf(input);
    setProblem("");
    setStuck(false);
    // 第一个字就是 ! 或 #：换一种输入方式，这个字本身不留下。
    const head = next[0];
    if (!mode && reason === "type" && typeof head === "string" && !draft.length) {
      const found = modes.find(item => head.startsWith(item.prefix) || (wide[item.prefix] !== undefined && head.startsWith(wide[item.prefix]!)));
      if (found) { setMode(found.id); next = sliceDraft(next, 1); }
    }
    setOwn(next);
    report(next, { reason, ...(from ? { from } : {}) });
  });

  const length = draftLength(draft);
  const filled = !isBlank(draft) || attachments.some(item => !item.kept) || quotes.length > 0;
  const running = activity === "running" || activity === "stopping";
  const blocked = activity === "offline" ? words.send.offline
    : refused ? refused
    : !filled ? words.send.empty
    : limit !== undefined && length > limit ? words.send.tooLong
    : attachments.some(item => item.state === "loading") ? words.send.attaching
    : attachments.some(item => item.state === "failed") ? words.send.attachFailed : "";

  if (stuck && !(blocked && filled)) setStuck(false);
  const problem = failure || (stuck && filled ? blocked : "");

  const submit = useLatest((how?: SendHow, at?: number) => {
    if (sending || disabled) return;
    if (blocked) {
      // 什么都没写时按回车不必提醒。
      if (filled) { setProblem(""); setStuck(true); announce(blocked, "assertive"); }
      return;
    }
    setProblem("");
    const whole = trimDraft(draft);
    const fail = (reason: unknown) => {
      const text = said(reason, words.send.failed);
      setProblem(text);
      announce(text, "assertive");
      editor.current?.focus();
    };
    const accept = (answer: unknown) => {
      if (answer === false) { fail(undefined); return; }
      setDraft(emptyDraft, "clear");
      if (mode) setMode(null);
    };
    try {
      const answer = onSubmit({
        draft: whole, text: draftText(whole), attachments, quotes, how: how ?? (running ? whileRunning : "send"),
        ...(mode ? { mode: mode.id } : {}), ...(at === undefined ? {} : { at }),
      });
      if (!(answer instanceof Promise)) { accept(answer); return; }
      setSending(true);
      const settle = (then: (value: unknown) => void) => (value: unknown) => { if (mounted.current) { setSending(false); then(value); } };
      answer.then(settle(accept), settle(fail));
    } catch (reason) { fail(reason); }
  });

  const stop = useLatest(onStop);
  const files = useLatest(onFiles);
  const canFiles = onFiles !== undefined && !disabled;
  const { open: pickFiles, input: picker } = useFilePick(list => { onFiles?.(list, "pick"); editor.current?.focus(); });

  const value = useMemo<ComposerValue>(() => ({
    draft, setDraft, editor, box, variant, disabled, activity, sending, attachments, quotes, filled, blocked, error: problem, dismiss: () => { setProblem(""); setStuck(false); },
    how: running ? whileRunning : "send", alternate, submit, stop: onStop ? () => { stop(); } : undefined, escapeStops, sendKey, length, limit, mode, setMode, modes,
    pickFiles: canFiles ? pickFiles : undefined, takeFiles: canFiles ? (list, via) => { files(list, via); } : undefined, keys,
  }), [draft, setDraft, variant, disabled, activity, sending, attachments, quotes, filled, blocked, problem, running, whileRunning, alternate, submit, onStop === undefined, stop, escapeStops, sendKey, length, limit, mode, setMode, modes, canFiles, pickFiles, files]);

  const refs = useMemo(() => mergeRefs(editor, editorRef), [editorRef]);
  return (
    <ComposerContext value={value}>
      <EditorRef value={refs}>
        <section aria-label={label ?? words.editor.label} data-variant={variant} data-activity={activity} data-sending={sending || undefined} data-mode={mode?.id} className={cx("du-prompt-composer", className)}>
          {canFiles && picker}
          {children}
        </section>
      </EditorRef>
    </ComposerContext>
  );
}

/** 圆角的那一块。文件拖到上面会盖一层提示。 */
export function ComposerBox({ className, children, onDrop, ref, ...rest }: ComponentPropsWithRef<"div">) {
  const words = usePromptWords();
  const composer = useComposer();
  const { takeFiles, box } = composer;
  const both = useMemo(() => mergeRefs(box, ref), [box, ref]);
  const drop = useFileDrop({ onDrop: data => { if (data.files.length) takeFiles?.([...data.files], "drop"); }, disabled: !takeFiles });
  return (
    <div {...rest} {...drop.props} ref={both} data-over={drop.over ? "" : undefined} className={cx("du-prompt-box", className)}
      // 点到空白处也算点到输入框。
      onMouseDown={event => {
        rest.onMouseDown?.(event);
        const target = event.target as HTMLElement;
        if (event.defaultPrevented || composer.disabled || target.closest("button,a,input,textarea,select,[contenteditable],[role=option],[popover],[tabindex],[data-hold]")) return;
        event.preventDefault();
        composer.editor.current?.focus("end");
      }}
      // 外面先看过，不要的可以拦下。
      onDrop={chain(onDrop, drop.props.onDrop)}>
      {children}
      {drop.over && <div className="du-prompt-curtain" aria-hidden="true"><Icon name="attach" size="lg" /><b>{words.attach.drop}</b><span>{words.attach.dropDetail}</span></div>}
    </div>
  );
}

export interface ComposerEditorProps extends Omit<PromptEditorProps, "value" | "defaultValue" | "onChange" | "onPasteFiles" | "onPasteText" | "ref" | "readOnly" | "disabled" | "panelAnchor"> {
  /** 收下一段长文字，通常变成一张附件卡片。给了它，长文字才会问。返回 false 就照常插入。 */
  onLongText?: (text: string) => void | false;
  /** 多长算长，默认 2000 字或 40 行。 */
  longText?: { characters?: number; lines?: number };
}

/** 接好输入栏的编辑器：回车发送、忙时改排队、Esc 停下、首字切换输入方式。 */
export function ComposerEditor({ onLongText, longText, onKeyDown, placeholder, code, minLines, maxLines, ...rest }: ComposerEditorProps) {
  const composer = useComposer();
  const words = usePromptWords();
  const refs = use(EditorRef);
  const touch = useMedia("(pointer: coarse)");
  const { variant, activity, mode, sendKey } = composer;
  const running = activity === "running" || activity === "stopping";
  const over = composer.limit !== undefined && composer.length > composer.limit;
  return (
    <PromptEditor {...rest} ref={refs} value={composer.draft} onChange={(draft, meta) => composer.setDraft(draft, meta.reason, meta.from)}
      disabled={composer.disabled} readOnly={composer.sending} invalid={over} panelAnchor={composer.box} panelSide={rest.panelSide ?? (variant === "hero" ? "bottom" : "top")}
      placeholder={mode?.placeholder ?? placeholder ?? words.editor.placeholder} code={mode?.code ?? code ?? false} sources={mode ? nothing : rest.sources ?? nothing}
      minLines={minLines ?? (variant === "hero" ? 2 : 1)} maxLines={maxLines ?? (variant === "compact" ? 5 : 10)} enterHint={sendKey === "enter" && !touch ? "send" : "enter"}
      onPasteFiles={composer.takeFiles ? files => composer.takeFiles?.(files, "paste") : undefined}
      onPasteText={onLongText ? text => {
        const long = text.length > (longText?.characters ?? 2000) || text.split("\n").length > (longText?.lines ?? 40);
        return long && onLongText(text) !== false;
      } : undefined}
      onKeyDown={event => {
        onKeyDown?.(event);
        if (event.defaultPrevented) return;
        const main = isApple() ? event.metaKey : event.ctrlKey;
        const combo = [main && "mod", event.altKey && "alt", event.shiftKey && "shift", event.key.toLowerCase()].filter(Boolean).join("+");
        const known = composer.keys.current.get(combo);
        if (known) { event.preventDefault(); known(); return; }
        if (event.key === "Enter") {
          if (event.altKey) { event.preventDefault(); composer.editor.current?.insert("\n", "type"); return; }
          if (event.shiftKey && !main) return;
          if (!main && (sendKey === "mod+enter" || touch)) return;
          event.preventDefault();
          if (event.repeat) return;
          composer.submit(main && running && (sendKey === "enter" || event.shiftKey) ? composer.alternate : undefined);
          return;
        }
        if (mode && composer.draft.length === 0 && (event.key === "Backspace" || event.key === "Escape")) { event.preventDefault(); composer.setMode(null); return; }
        if (event.key === "Escape" && activity === "running" && composer.escapeStops && composer.stop) { event.preventDefault(); composer.stop(); }
      }} />
  );
}

/** 附件、引用、收件人这些排在文字上面的内容。空的时候不占地方。 */
export function ComposerShelf({ className, ...rest }: ComponentPropsWithRef<"div">) {
  return <div {...rest} className={cx("du-prompt-shelf", className)} />;
}

export interface ComposerBarProps extends RootProps { start?: ReactNode; end?: ReactNode; }

/** 文字下面的一排。左边选做法，右边是发送。窄了左边先收起文字。 */
export function ComposerBar({ start, end, className, style, ref }: ComposerBarProps) {
  return <div style={style} ref={ref} className={cx("du-prompt-bar", className)}><div className="du-prompt-bar-start">{start}</div><div className="du-prompt-bar-end">{end}</div></div>;
}

/** 标明正处在哪一种输入方式，按一下退出。 */
export function ComposerMode({ className, style, ref }: RootProps<HTMLButtonElement>) {
  const { mode, setMode, editor } = useComposer();
  const words = usePromptWords();
  if (!mode) return null;
  return (
    <button style={style} ref={ref} type="button" className={cx("du-prompt-mode", className)} aria-label={words.mode.leave(mode.name)} onClick={() => { setMode(null); editor.current?.focus(); }}>
      {mode.icon && <Icon name={mode.icon} size="sm" />}<span>{mode.name}</span><Icon name="close" size="xs" />
    </button>
  );
}

export interface ComposerFootProps extends RootProps { children?: ReactNode; /** 左边那几枚后面的说明，放不下另起一行，总是写全。 */ description?: ReactNode; end?: ReactNode }

/** 那一行的样子。输入框换成别的、或者根本没有输入框时，也能单独放在同一个位置。 */
export function FootLine({ children, description, end, className, style, ref }: ComposerFootProps) {
  return <div style={style} ref={ref} className={cx("du-prompt-foot", className)}>
    <div className="du-prompt-foot-start">{typeof children === "string" ? <span className="du-prompt-foot-label" title={children}>{children}</span> : children}{description && <span className="du-prompt-foot-note">{description}</span>}</div>
    <div className="du-prompt-foot-end">{end}</div>
  </div>;
}

/** 外框下面的一行：出了问题说问题，平常放提示。 */
export function ComposerFoot({ children, description, end }: ComposerFootProps) {
  const { error, dismiss, length, limit } = useComposer();
  const words = usePromptWords();
  const over = limit === undefined ? 0 : length - limit;
  const near = limit !== undefined && length > limit * 0.9;
  if (!error && !near && !children && !description && !end) return null;
  const wrong = error && <span className="du-prompt-foot-problem"><Icon name="alert" size="sm" /><span>{error}</span><button type="button" aria-label={words.close} onClick={dismiss}><Icon name="close" size="xs" /></button></span>;
  // 有说明的一行里，左边是能选的东西，出了问题也留着，问题写在说明的位置。
  return (
    <FootLine description={description && wrong || description} end={<>
      {near && <span className="du-prompt-foot-count" data-over={over > 0 || undefined}>{over > 0 ? words.editor.tooLong(over) : `${length} / ${limit}`}</span>}
      {end}
    </>}>
      {!description && wrong || children}
    </FootLine>
  );
}

/** 草稿里提到了几样东西，给应用做统计或提示。 */
export const mentionsOf = (draft: PromptDraft, kind?: string) => draft.filter(isToken).filter(token => kind === undefined || token.kind === kind);
