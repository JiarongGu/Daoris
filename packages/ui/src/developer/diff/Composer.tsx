/** 写评论：Ctrl+回车发出，Esc 收起；写了字再按 Esc 先问一句，不丢已写的内容。 */
import { Area } from "../../foundation/input.tsx";
import { use, useEffect, useId, useRef, useState, type KeyboardEvent } from "react";
import { Icon } from "../parts/icons.tsx";
import { Button, IconButton } from "../../foundation/button.tsx";
import { isComposing, type RootProps, cx } from "../../foundation/utils.ts";
import { useTask } from "../hooks/basics.ts";
import { DraftContext } from "../hooks/drafts.ts";
import { useWords } from "../words.ts";
import { CommentBody } from "./CommentBody.tsx";
import "../../foundation/input.css";
import "../styles/base.css";
import { Segments } from "../../foundation/segments.tsx";
import "../styles/review.css";

export interface CodeCommentComposerProps extends RootProps {
  /** 说明这条评论写在哪里。 */
  place?: string;
  initial?: string;
  placeholder?: string;
  /** 给了原来的几行，就能插入「建议改成」。 */
  original?: readonly string[];
  language?: string;
  submitLabel?: string;
  /** 第二个提交按钮，例如「先攒着」；给了它就排在主按钮的位置。 */
  draftLabel?: string;
  onSubmit: (body: string, options: { draft: boolean }) => unknown;
  onCancel?: () => void;
  onChange?: (body: string) => void;
  autoFocus?: boolean;
  /** 给了名字，没写完的字就留着，框消失再出现时还在。 */
  keep?: string;
  limit?: number;
}

export function CodeCommentComposer({
  place, initial = "", placeholder, original, language, submitLabel, draftLabel, onSubmit, onCancel, onChange, autoFocus = true, keep, limit = 20000, className, style, ref,
}: CodeCommentComposerProps) {
  const words = useWords();
  const id = useId();
  const store = use(DraftContext);
  const [kept] = useState(() => keep === undefined ? undefined : store?.get(keep));
  const [text, setText] = useState(kept ?? initial);
  const [view, setView] = useState<"write" | "preview">("write");
  const [leaving, setLeaving] = useState(false);
  const { busy, error, clear, run } = useTask();
  const area = useRef<HTMLTextAreaElement>(null);
  const dirty = text.trim() !== "" && text !== initial;
  const over = text.length > limit;
  const ready = text.trim() !== "" && !over && !busy;

  useEffect(() => {
    const node = area.current;
    // 接着上次没写完的，不抢焦点：多半只是滚回来了。
    if (!autoFocus || kept || !node) return;
    node.focus({ preventScroll: true });
    node.setSelectionRange(node.value.length, node.value.length);
  }, [autoFocus, kept]);

  const write = (next: string) => {
    setText(next);
    onChange?.(next);
    if (keep !== undefined) store?.set(keep, next);
    setLeaving(false);
    if (error) clear();
  };
  const submit = async (draft: boolean) => {
    if (!ready) return;
    if (!await run(() => onSubmit(text.trim(), { draft }))) return;
    forget();
    setText("");
  };
  const cancel = () => {
    if (busy) return;
    if (dirty && !leaving) setLeaving(true);
    else leave();
  };
  const leave = () => { forget(); onCancel?.(); };
  const forget = () => { if (keep !== undefined) store?.delete(keep); };
  /** 用浏览器自己的插入，撤销还能退回去。 */
  const insert = (piece: string, select?: [number, number]) => {
    const node = area.current;
    if (!node) return;
    node.focus();
    const from = node.selectionStart;
    if (!document.execCommand("insertText", false, piece)) node.setRangeText(piece, from, node.selectionEnd, "end");
    write(node.value);
    if (select) node.setSelectionRange(from + select[0], from + select[1]);
  };
  const suggest = () => {
    const node = area.current;
    if (!node || !original) return;
    const lead = node.selectionStart > 0 && node.value[node.selectionStart - 1] !== "\n" ? "\n" : "";
    const code = original.join("\n");
    insert(`${lead}\`\`\`suggestion\n${code}\n\`\`\`\n`, [lead.length + 14, lead.length + 14 + code.length]);
  };
  const press = (event: KeyboardEvent) => {
    if (isComposing(event)) return;
    event.stopPropagation();
    const mod = event.ctrlKey || event.metaKey;
    if (event.key === "Enter" && mod) { event.preventDefault(); void submit(!!draftLabel && !event.shiftKey); }
    else if (event.key === "Escape") { event.preventDefault(); cancel(); }
    else if (mod && event.key.toLowerCase() === "e" && view === "write") {
      event.preventDefault();
      const node = area.current;
      if (node) insert(`\`${node.value.slice(node.selectionStart, node.selectionEnd)}\``);
    }
  };

  return (
    <div style={style} ref={ref} className={cx("du-foundation-field du-developer-composer", className)} data-stack data-size="sm" onKeyDown={press} data-busy={busy || undefined}>
      <div className="du-developer-composer-bar">
        {place && <span className="du-developer-composer-place" id={`${id}-place`}>{place}</span>}
        <span className="du-developer-tools">
          {view === "write" && original && <IconButton size="xs" icon={<Icon name="suggest" size="sm" />} label={words.insertSuggestion} onClick={suggest} />}
          <Segments size="sm"
            label={words.composerView} value={view} onChange={setView}
            options={[{ value: "write", label: words.write }, { value: "preview", label: words.preview, disabled: !text.trim() }]}
          />
        </span>
      </div>
      {view === "write" ? (
        <Area
          bare size="sm" ref={area} value={text} minRows={3} maxRows={16} readOnly={busy} placeholder={placeholder ?? words.commentPlaceholder}
          aria-label={placeholder ?? words.comment} aria-describedby={place ? `${id}-place` : undefined} aria-invalid={over || undefined}
          onChange={write}
        />
      ) : <div className="du-developer-composer-preview"><CommentBody body={text} language={language} original={original} /></div>}
      {error && <p className="du-developer-composer-problem" role="alert">{words.notSent}{error && `：${error}`}</p>}
      <footer>
        {leaving ? (
          <>
            <span role="alert">{words.discardQuestion}</span>
            <Button size="xs" variant="ghost" onClick={() => { setLeaving(false); area.current?.focus(); }}>{words.keepWriting}</Button>
            <Button size="xs" tone="danger" onClick={leave}>{words.discard}</Button>
          </>
        ) : (
          <>
            <span className="du-developer-composer-count" data-over={over || undefined}>{text.length > limit * 0.9 ? `${text.length} / ${limit}` : ""}</span>
            {onCancel && <Button size="xs" variant="ghost" disabled={busy} onClick={cancel}>{words.cancel}</Button>}
            {draftLabel ? (
              <>
                <Button size="xs" disabled={!ready} onClick={() => void submit(false)}>{submitLabel ?? words.commentNow}</Button>
                <Button size="xs" variant="solid" busy={busy} disabled={!ready && !busy} shortcut="mod+enter" onClick={() => void submit(true)}>{draftLabel}</Button>
              </>
            ) : <Button size="xs" variant="solid" busy={busy} disabled={!ready && !busy} shortcut="mod+enter" onClick={() => void submit(false)}>{submitLabel ?? words.send}</Button>}
          </>
        )}
      </footer>
    </div>
  );
}
