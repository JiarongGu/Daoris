import { useCallback, useId, useImperativeHandle, useMemo, useRef, useState, useSyncExternalStore } from "react";
import type { ReactNode, Ref } from "react";
import { IconButton } from "../../foundation/button.tsx";
import { countText, cx, isMac, useControlled, useEvent } from "../core/base.ts";
import { useWords } from "../core/words.tsx";
import { useFileDrop } from "../../files/drop.ts";
import { AttachmentTray, FilePicker } from "../attach/Attachments.tsx";
import { longText } from "../attach/store.ts";
import type { Attachment, AttachmentStore } from "../attach/store.ts";
import { toMarkdown, toText } from "../rich/convert.ts";
import { caret, emptyDoc, isEmptyDoc, isVoid, plainOf } from "../rich/model.ts";
import type { Doc } from "../rich/model.ts";
import { RichEditor } from "../rich/RichEditor.tsx";
import type { RichHandle } from "../rich/RichEditor.tsx";
import type { Trigger } from "../rich/suggest.tsx";
import { RichToolbar } from "../rich/Toolbar.tsx";
import "../styles/base.css";
import "../styles/compose.css";

export interface ComposerMessage {
  doc: Doc;
  markdown: string;
  text: string;
  attachments: readonly Attachment[];
  references: readonly ComposerReference[];
}

/** 随消息带上的上下文：引用的一段话、选中的代码、一个任务 */
export interface ComposerReference {
  id: string;
  label: string;
  /** 引用的原文，最多显示两行 */
  excerpt?: string;
  icon?: ReactNode;
}

export interface QueuedMessage {
  id: string;
  text: string;
}

export interface ComposerHandle {
  focus: () => void;
  editor: RichHandle | null;
  send: () => void;
}

export interface ComposerProps {
  value?: Doc;
  defaultValue?: Doc;
  /** 草稿变了，拿去存 */
  onChange?: (doc: Doc) => void;
  /** 发送。先清空再调用；返回 false 或抛错，内容和附件都放回来 */
  onSend: (message: ComposerMessage) => void | boolean | Promise<void | boolean>;
  /** 对方正在工作：没写字时按钮是停止，写了字就是排队 */
  busy?: boolean;
  onStop?: () => void;
  attachments?: AttachmentStore;
  references?: readonly ComposerReference[];
  onRemoveReference?: (id: string) => void;
  /** 正在排队的消息 */
  queue?: readonly QueuedMessage[];
  onQueueRemove?: (id: string) => void;
  onQueueEdit?: (id: string) => void;
  triggers?: readonly Trigger[];
  /** 发过的消息，新的在后；空着按上键取回 */
  history?: readonly Doc[];
  placeholder?: string;
  sendOn?: "enter" | "mod-enter";
  /** 字数上限 */
  limit?: number;
  /** 粘贴超过这么多字就转成附件 */
  longPaste?: number;
  /** 底部左侧：模型、权限、项目 */
  start?: ReactNode;
  /** 发送按钮左边：用量、语音 */
  end?: ReactNode;
  /** 撰写框下面一行小字 */
  note?: ReactNode;
  disabled?: boolean;
  /** 不能写时说明原因，例如正在连接 */
  disabledReason?: string;
  autoFocus?: boolean;
  minRows?: number;
  maxRows?: number;
  "aria-label"?: string;
  className?: string;
  ref?: Ref<ComposerHandle>;
}

/** 去掉首尾的空段落 */
export function trimDoc(doc: Doc): Doc {
  const full = (block: Doc[number]) => isVoid(block) || plainOf(block).trim() !== "";
  const from = doc.findIndex(full);
  if (from < 0) return emptyDoc();
  let to = doc.length;
  while (to > from && !full(doc[to - 1]!)) to -= 1;
  return doc.slice(from, to);
}

/** 撰写框：富文本、附件、引用、命令、排队与停止，都在一个框里。 */
export function Composer(props: ComposerProps) {
  const {
    value, defaultValue, onChange: onValueChange, onSend, busy, onStop, attachments, references = none, onRemoveReference, queue = none, onQueueRemove, onQueueEdit,
    triggers, history = none, placeholder, sendOn = "enter", limit, longPaste = 6000, start, end, note, disabled, disabledReason, autoFocus,
    minRows = 1, maxRows = 12, "aria-label": label, className, ref,
  } = props;
  const words = useWords();
  const hint = useId();
  const [doc, setDoc] = useControlled<Doc>(value, defaultValue ?? emptyDoc, onValueChange);
  const [format, setFormat] = useState(false);
  const [tall, setTall] = useState(false);
  const [problem, setProblem] = useState<{ text: string; failed: boolean } | null>(null);
  const [sending, setSending] = useState(false);
  const editor = useRef<RichHandle>(null);
  const [handle, setHandle] = useState<RichHandle | null>(null);
  const attach = useCallback((node: RichHandle | null) => {
    editor.current = node;
    setHandle(node);
  }, []);
  const back = useRef(-1);
  const files = useSyncExternalStore(attachments?.subscribe ?? idle, attachments?.snapshot ?? nothing, attachments?.snapshot ?? nothing);

  const items = files?.items ?? none;
  const total = useMemo(() => (limit === undefined ? 0 : countText(toText(doc))), [doc, limit]);
  const empty = isEmptyDoc(doc) && !items.length;
  const over = limit !== undefined && total > limit;
  const uploading = items.some((item) => item.state === "waiting" || item.state === "uploading");
  const blocked = disabled ? disabledReason ?? "" : empty ? words.writeFirst : over ? words.overLimit : uploading ? words.waitUploads : null;
  // 发送失败的原因留到动手改为止；“正在上传”之类的，情况一变就不再提
  const said = problem && (problem.failed || problem.text === blocked) ? problem.text : null;
  const stops = Boolean(busy) && empty && onStop !== undefined;

  const send = useEvent(async () => {
    if (sending) return;
    if (blocked !== null) {
      // 空着按回车不必说什么，其余要说清楚为什么没发出去
      if (!empty || disabled) setProblem({ text: blocked, failed: false });
      return;
    }
    const kept = trimDoc(doc);
    const taken = attachments?.take() ?? none;
    setDoc(emptyDoc());
    back.current = -1;
    setProblem(null);
    setTall(false);
    setSending(true);
    let answer: void | boolean = false;
    let reason = "";
    try {
      answer = await onSend({ doc: kept, markdown: toMarkdown(kept), text: toText(kept), attachments: taken, references });
    } catch (thrown) {
      reason = thrown instanceof Error ? thrown.message : String(thrown);
    }
    setSending(false);
    if (answer !== false) return;
    // 没发出去：放回来；这期间又写了的接在后面
    const now = editor.current?.store.state.doc ?? emptyDoc();
    setDoc(isEmptyDoc(now) ? kept : [...kept, ...now]);
    attachments?.giveBack(taken);
    setProblem({ text: reason || words.submitFailed, failed: true });
  });

  useImperativeHandle(ref, () => ({
    focus: () => editor.current?.focus("end"),
    get editor() {
      return editor.current;
    },
    send: () => void send(),
  }), [send]);

  const drop = useFileDrop({ onDrop: (data) => void attachments?.receive(data, "drop"), disabled: disabled || !attachments });
  const recall = (by: 1 | -1): boolean => {
    const next = back.current < 0 ? (by > 0 ? -1 : history.length - 1) : back.current + by;
    if (by > 0 && back.current < 0) return false;
    if (next < 0) return false;
    if (next >= history.length) {
      back.current = -1;
      setDoc(emptyDoc());
      return true;
    }
    back.current = next;
    setProblem(null);
    const old = history[next]!;
    setDoc(old);
    requestAnimationFrame(() => editor.current?.store.select(caret(old.length - 1, Infinity)));
    return true;
  };
  const sendKey = sendOn === "enter" ? (isMac ? "↩" : "Enter") : isMac ? "⌘↩" : "Ctrl+Enter";

  return (
    <div className={cx("du-forms-composer-box", className)}>
      {queue.length ? (
        <ul className="du-forms-queue" aria-label={words.queued}>
          {queue.map((one) => (
            <li key={one.id}>
              <span>{words.queued}</span>
              <p title={one.text}>{one.text}</p>
              {onQueueEdit ? <IconButton size="xs" icon="edit" label={words.editQueued} onClick={() => onQueueEdit(one.id)} /> : null}
              {onQueueRemove ? <IconButton size="xs" icon="close" label={words.removeQueued} onClick={() => onQueueRemove(one.id)} /> : null}
            </li>
          ))}
        </ul>
      ) : null}
      <div
        {...drop.props}
        className={cx("du-forms-composer", tall && "is-tall", disabled && "is-disabled", drop.over && "is-over")}
        // 点框里任何空处都落到正文
        onMouseDown={(event) => {
          if (disabled || (event.target as HTMLElement).closest("button,a,input,textarea,[contenteditable],[popover],dialog,li")) return;
          event.preventDefault();
          editor.current?.focus();
        }}
      >
        {references.length ? (
          <ul className="du-forms-references" aria-label={words.references}>
            {references.map((one) => (
              <li key={one.id}>
                {one.icon ? <span className="du-forms-slot">{one.icon}</span> : null}
                <div>
                  <b>{one.label}</b>
                  {one.excerpt ? <p>{one.excerpt}</p> : null}
                </div>
                {onRemoveReference ? <IconButton size="xs" icon="close" label={words.removeItem(one.label)} onClick={() => onRemoveReference(one.id)} /> : null}
              </li>
            ))}
          </ul>
        ) : null}
        {attachments ? <AttachmentTray attachments={attachments} disabled={disabled} /> : null}
        {format && handle ? <RichToolbar store={handle.store} compact className="is-composer" /> : null}
        <RichEditor
          ref={attach}
          bare
          aria-label={label ?? words.composer}
          aria-describedby={hint}
          value={doc}
          onChange={(next) => {
            setDoc(next);
            setProblem(null);
          }}
          disabled={disabled}
          placeholder={(disabled && disabledReason) || (placeholder ?? words.composerPlaceholder)}
          triggers={triggers}
          bubble={!format}
          minRows={tall ? 16 : minRows}
          maxRows={tall ? 28 : maxRows}
          autoFocus={autoFocus}
          submitOn={sendOn}
          onSubmit={() => void send()}
          onFiles={attachments ? (pasted) => attachments.add(pasted, "paste") : undefined}
          onPasteText={attachments ? (text) => longText(text, longPaste) && attachments.addText(text) !== null : undefined}
          onKeyDown={(event) => {
            if (event.shiftKey || event.ctrlKey || event.metaKey || event.altKey) return;
            // 空着，或者正停在取回的旧消息上且没改过，上下键才翻历史
            const recalled = back.current >= 0 && history[back.current] === doc;
            if ((event.key === "ArrowUp" && (isEmptyDoc(doc) || recalled) && recall(-1)) || (event.key === "ArrowDown" && recalled && recall(1))) event.preventDefault();
          }}
        />
        <div className="du-forms-composer-foot">
          {attachments ? (
            <FilePicker size="sm" icon={start ? "plus" : "attach"} label={words.addFiles} accept={attachments.options.accept} disabled={disabled || attachments.full} onFiles={(picked) => attachments.add(picked)} />
          ) : null}
          <IconButton size="sm" icon="text" label={format ? words.hideFormat : words.showFormat} pressed={format} disabled={disabled} onClick={() => setFormat(!format)} />
          {start ? <div className="du-forms-composer-slot">{start}</div> : null}
          <span className="du-forms-grow" />
          {limit !== undefined && total > limit * 0.8 ? <span className={cx("du-forms-counter is-near", over && "is-over")}>{over ? words.overBy(total - limit) : `${total}/${limit}`}</span> : null}
          {end}
          <IconButton size="sm" icon={tall ? "shrink" : "expand"} label={tall ? words.shrinkEditor : words.expandEditor} pressed={tall} disabled={disabled} onClick={() => {
            setTall(!tall);
            editor.current?.focus();
          }} className="du-forms-tall" />
          {stops ? (
            <IconButton variant="solid" tone="neutral" icon="stop" label={words.stop} className="du-forms-send" onClick={onStop} />
          ) : (
            <IconButton
              variant="solid"
              icon="arrowUp"
              className="du-forms-send"
              // 能得到焦点、能说出原因，但按了不发
              disabledReason={sending ? undefined : blocked ?? undefined}
              busy={sending}
              label={busy ? words.sendLater : words.send}
              hint={`${busy ? words.sendLater : words.send}（${sendKey}）`}
              onMouseDown={(event) => event.preventDefault()}
              onClick={() => void send()}
            />
          )}
        </div>
        {drop.over ? <div className="du-forms-composer-over">{words.dropAttachment}</div> : null}
      </div>
      <div id={hint} className="du-forms-composer-note">
        {said ? <span role="alert" className="is-wrong">{said}</span> : note ?? <span>{words.sendKey(sendKey)} · {words.newlineKey(sendOn === "enter" ? (isMac ? "⇧↩" : "Shift+Enter") : isMac ? "↩" : "Enter")}</span>}
      </div>
    </div>
  );
}

const none: readonly never[] = [];
const idle = () => () => undefined;
const nothing = () => null;
