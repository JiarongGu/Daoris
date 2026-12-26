/*
  写字的地方。文字里能夹标记，标记整枚进出；中文输入法组词时什么都不动它。
  浏览器负责打字本身，删除、换行、粘贴、撤销由这里算，结果每次都一样。
  系统辅助功能替人填字时直接换掉页面上的内容，不发输入事件，所以还要看着内容本身有没有变。
*/
import { continueList } from "./marks.ts";
import {
  useEffect, useId, useImperativeHandle, useLayoutEffect, useReducer, useRef, useState,
  type CSSProperties, type ClipboardEvent, type DragEvent, type KeyboardEvent, type Ref, type RefObject,
} from "react";
import { createPortal } from "react-dom";
import { useLatest } from "../../foundation/hooks.ts";
import type { IconName } from "../../foundation/Icon.tsx";
import { cx, isApple, isComposing } from "../../foundation/utils.ts";
import { atEdge, inToken, isPlain, paint, positionOf, rangeOf, read, readSelection, showCaret, tokenHosts, writeSelection, type Range2, type TokenHost } from "../core/dom.ts";
import { MARK, draftLength, draftOf, draftText, emptyDraft, flatText, isBlank, isToken, movePosition, parseDraft, rebaseDraft, replaceDraft, sameDraft, sliceDraft, stepLength, tokensIn } from "../core/draft.ts";
import { Layer } from "../core/Layer.tsx";
import { useOptionCursor } from "../core/Options.tsx";
import { findTrigger } from "../core/trigger.ts";
import { UndoStack } from "../core/undo.ts";
import type { DraftMeta, DraftPoint, DraftReason, PromptDraft, PromptRecord, PromptSource, PromptToken } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { SuggestPanel } from "./SuggestPanel.tsx";
import { TokenChip } from "./TokenChip.tsx";
import { useSuggest } from "./useSuggest.ts";
import "../styles/editor.css";

/** 复制时除了文字还带上标记，粘回来还是标记。 */
const CLIP = "application/x-du-prompt";

export interface PromptEditorHandle {
  readonly element: HTMLElement | null;
  focus: (at?: "start" | "end") => void;
  /** 在光标处放进文字或标记；没有光标就放在末尾。 */
  insert: (content: string | PromptDraft, reason?: DraftReason) => void;
  /** 像自己打了触发字符一样，打开 @ 或 / 的面板。 */
  openSource: (trigger: string) => void;
  undo: () => void;
  redo: () => void;
}

export interface PromptEditorProps {
  value?: PromptDraft;
  defaultValue?: string | PromptDraft;
  onChange?: (draft: PromptDraft, meta: DraftMeta) => void;
  /** 读屏用的名字。 */
  label?: string;
  placeholder?: string;
  sources?: readonly PromptSource[];
  /** 接在后面的浅色建议，Tab 采用。 */
  ghost?: string | undefined;
  onGhostAccept?: () => void;
  /** 上下键翻出来的旧话，新的在前。 */
  history?: readonly PromptRecord[];
  /** 从几行起、最多几行，再多就在里面滚动。 */
  minLines?: number;
  maxLines?: number;
  code?: boolean;
  readOnly?: boolean;
  disabled?: boolean;
  invalid?: boolean;
  autoFocus?: boolean;
  describedBy?: string | undefined;
  /** 软键盘回车键上的字。 */
  enterHint?: "send" | "enter" | "done";
  /** 先于编辑器自己的处理；preventDefault 之后编辑器不再处理。@ 面板开着时，它用到的键不会到这里。 */
  onKeyDown?: (event: KeyboardEvent<HTMLDivElement>) => void;
  /** 返回 true 表示已收下，不再插进文字。按 Shift 粘贴时不问。 */
  onPasteText?: (text: string) => boolean;
  onPasteFiles?: (files: File[]) => void;
  onTokenPress?: (token: PromptToken, element: HTMLElement) => void;
  onFocusChange?: (focused: boolean) => void;
  /** @ 面板贴着谁、和谁一样宽，默认是编辑器自己。 */
  panelAnchor?: RefObject<HTMLElement | null>;
  panelSide?: "top" | "bottom";
  className?: string;
  ref?: Ref<PromptEditorHandle>;
}

const noSources: readonly PromptSource[] = [];
const noHistory: readonly PromptRecord[] = [];

const same = (a: readonly TokenHost[], b: readonly TokenHost[]) => a.length === b.length && a.every((item, i) => item.key === b[i]!.key && item.token === b[i]!.token);

export function PromptEditor({
  value: given, defaultValue, onChange: onValueChange, label, placeholder, sources = noSources, ghost, onGhostAccept, history = noHistory,
  minLines = 1, maxLines = 10, code, readOnly, disabled, invalid, autoFocus, describedBy, enterHint, onKeyDown, onPasteText, onPasteFiles, onTokenPress, onFocusChange,
  panelAnchor, panelSide = "top", className, ref,
}: PromptEditorProps) {
  const words = usePromptWords();
  const panel = useId();
  const root = useRef<HTMLDivElement>(null);
  const [own, setOwn] = useState(() => draftOf(defaultValue));
  const value = given ?? own;
  const report = useLatest(onValueChange);

  /* 页面上现在的内容与光标。React 的状态晚一步，这里总是新的。 */
  const now = useRef<PromptDraft>(emptyDraft);
  const at = useRef<Range2>({ start: 0, end: 0 });
  const composing = useRef(false);
  const plainPaste = useRef(false);
  const watch = useRef<MutationObserver>(undefined);
  const undo = useRef<UndoStack>(undefined);
  undo.current ??= new UndoStack();
  const recall = useRef<{ index: number; kept: PromptDraft; shown: PromptDraft }>(undefined);

  const [hosts, setHosts] = useState<readonly TokenHost[]>([]);
  const [caret, setCaret] = useState<Range2>({ start: 0, end: 0 });
  const [focused, setFocused] = useState(false);
  const [busyTyping, setBusyTyping] = useState(false);
  const [closed, setClosed] = useState("");
  const [, redraw] = useReducer((n: number) => n + 1, 0);

  const settle = (range: Range2) => {
    at.current = range;
    setCaret(old => old.start === range.start && old.end === range.end ? old : range);
    const node = root.current;
    if (!node) return;
    const next = tokenHosts(node);
    setHosts(old => same(old, next) ? old : next);
  };
  /** 自己画的不是别人填的，不用再读回来。 */
  const draw = (node: HTMLElement, draft: PromptDraft) => { paint(node, draft); watch.current?.takeRecords(); };
  const say = (next: PromptDraft, reason: DraftReason, from: DraftPoint) => { setOwn(next); redraw(); report(next, { reason, from }); };

  /** 由这里算出来的改动。 */
  const commit = (next: PromptDraft, start: number, reason: DraftReason, join = "", end = start) => {
    const node = root.current;
    if (!node) return;
    const from = { draft: now.current, ...at.current };
    undo.current!.record(from, join);
    now.current = next;
    draw(node, next);
    if (document.activeElement === node) { writeSelection(node, start, end); showCaret(node); }
    settle({ start, end });
    say(next, reason, from);
  };
  const splice = (from: number, to: number, content: string | PromptDraft, reason: DraftReason, join = "") => {
    const piece = draftOf(content);
    commit(replaceDraft(now.current, from, to, piece), from + draftLength(piece), reason, join);
  };

  /** 加粗、斜体写成 Markdown 的记号，再按一次去掉。 */
  const mark = (sign: string) => {
    const { start, end } = at.current, flat = flatText(now.current), size = sign.length, inner = sliceDraft(now.current, start, end);
    if (flat.slice(Math.max(0, start - size), start) === sign && flat.slice(end, end + size) === sign) commit(replaceDraft(now.current, start - size, end + size, inner), start - size, "type", "", end - size);
    else commit(replaceDraft(now.current, start, end, [sign, ...inner, sign]), start + size, "type", "", end + size);
  };

  /** 浏览器已经改好的，读回来。filled 是没有经过输入事件、从外面填进来的：自成一步，光标跟着原来的字走。 */
  const absorb = (filled = false) => {
    const node = root.current;
    if (!node) return;
    watch.current?.takeRecords();
    const next = read(node), fixed = readOnly || disabled;
    const range = readSelection(node) ?? { start: draftLength(next), end: draftLength(next) };
    if (fixed || !isPlain(node)) {
      const show = fixed ? now.current : next;
      node.replaceChildren();
      draw(node, show);
      if (document.activeElement === node) writeSelection(node, Math.min(range.start, draftLength(show)));
      if (fixed) { settle(range); return; }
    }
    if (sameDraft(next, now.current)) { settle(range); return; }
    if (filled) { commit(next, movePosition(now.current, next, at.current.end), "type"); return; }
    const typed = flatText(next)[range.start - 1] ?? "", from = { draft: now.current, ...at.current };
    undo.current!.record(from, /\s/.test(typed) ? "" : "type");
    now.current = next;
    settle(range);
    say(next, "type", from);
  };

  /** 组词结束。组词时外面换过内容（上一句发出去了），页面上还是旧的：以外面的为准，只放进这次组出来的字。 */
  const composed = () => {
    const node = root.current, from = { draft: now.current, ...at.current };
    composing.current = false;
    setBusyTyping(false);
    if (!node || readOnly || sameDraft(value, from.draft)) { absorb(); return; }
    const next = read(node), caret = readSelection(node)?.start ?? draftLength(next);
    undo.current!.record(from);
    now.current = value;
    at.current = { start: draftLength(value), end: draftLength(value) };
    const joined = rebaseDraft(from, next, value);
    commit(joined, movePosition(next, joined, caret), "type");
  };

  const step = (direction: "back" | "forward") => {
    const node = root.current;
    if (!node || readOnly) return;
    const from = now.current, next = undo.current![direction]({ draft: from, ...at.current });
    if (!next) return;
    now.current = next.draft;
    draw(node, next.draft);
    if (document.activeElement === node) { writeSelection(node, next.start, next.end); showCaret(node); }
    settle({ start: next.start, end: next.end });
    say(next.draft, "undo", { draft: from });
  };

  // 外面给了不一样的内容：清空、填入历史、换了一个对话。
  useLayoutEffect(() => {
    const node = root.current;
    if (!node || composing.current) return;
    const first = node.childNodes.length === 0;
    if (!first && (value === now.current || sameDraft(value, now.current))) return;
    if (!first) undo.current!.record({ draft: now.current, ...at.current });
    // 光标跟着自己写的字走：上一句离开了，正写着的下一句还在光标下面。
    const end = first ? draftLength(value) : movePosition(now.current, value, at.current.end);
    now.current = value;
    draw(node, value);
    if (document.activeElement === node) { writeSelection(node, end); showCaret(node); }
    settle({ start: end, end });
  });

  useEffect(() => {
    if (autoFocus) focus("end");
  }, []);

  /* ------------------------------------------------ @ 与 / */
  const flat = flatText(value);
  const match = focused && !busyTyping && !readOnly && sources.length > 0 && caret.start === caret.end
    ? findTrigger(flat, caret.start, sources.map(source => ({ char: source.trigger, aliases: source.aliases, where: source.where }))) : undefined;
  const spot = match ? `${match.trigger}${match.from}` : "";
  if (closed && closed !== spot) setClosed("");
  const suggest = useSuggest(sources, match && closed !== spot ? match : undefined);
  const hopeless = !!match && !suggest.busy && suggest.flat.length === 0 && match.query.length > 12;
  const open = !!match && closed !== spot && !hopeless;

  const leave = () => suggest.leave();
  const choose = (index: number) => {
    const picked = suggest.flat[index];
    if (!picked || !match || picked.item.unavailable) return;
    const { source, item } = picked;
    if (item.more) {
      splice(match.from + 1, match.to, "", "insert");
      suggest.enter(item);
      return;
    }
    if (item.run) {
      splice(match.from, match.to, "", "insert");
      item.run();
      return;
    }
    if (item.insert !== undefined) { splice(match.from, match.to, item.insert, "insert"); return; }
    const token: PromptToken = {
      id: item.id, kind: source.id, label: item.label, text: source.trigger + item.label,
      ...(item.description === undefined ? {} : { description: item.description }), ...(typeof item.icon === "string" ? { icon: item.icon as IconName } : {}), ...(item.args === undefined ? {} : { args: item.args }),
      ...item.token,
    };
    const spaced = /\s/.test(flatText(now.current)[match.to] ?? "");
    splice(match.from, match.to, spaced ? [token] : [token, " "], "insert");
  };
  const firstFree = Math.max(0, suggest.flat.findIndex(row => !row.item.unavailable));
  const cursor = useOptionCursor(suggest.flat.length, firstFree, choose, `${spot}|${match?.query}|${suggest.path.length}|${suggest.flat[0]?.item.id}`);

  /* ------------------------------------------------ 浅色建议 */
  const end = draftLength(value);
  const atEnd = caret.start === end && caret.end === end;
  const last = value.at(-1);
  const command = [...value].reverse().find(isToken);
  const args = command?.args && /^\s+$/.test(flat.slice(flat.lastIndexOf(MARK) + 1)) ? command.args : undefined;
  const offered = ghost && !readOnly && !open && !busyTyping && (end === 0 || (atEnd && focused && typeof last === "string" && !last.endsWith("\n"))) ? ghost : undefined;

  /* ------------------------------------------------ 键盘 */
  const turnPage = (back: boolean): boolean => {
    const node = root.current;
    if (!node || history.length === 0 || at.current.start !== at.current.end || !atEdge(node, back ? "top" : "bottom")) return false;
    const held = recall.current && sameDraft(recall.current.shown, now.current) ? recall.current : undefined;
    if (!held && (!back || !isBlank(now.current))) return false;
    const index = (held?.index ?? -1) + (back ? 1 : -1);
    if (index >= history.length) return !!held;
    const kept = held?.kept ?? now.current;
    const shown = index < 0 ? kept : draftOf(history[index]!.draft);
    recall.current = index < 0 ? undefined : { index, kept, shown };
    commit(shown, draftLength(shown), "recall");
    return true;
  };

  const keys = (event: KeyboardEvent<HTMLDivElement>) => {
    if (isComposing(event)) return;
    const main = isApple() ? event.metaKey : event.ctrlKey;
    plainPaste.current = main && event.shiftKey && event.key.toLowerCase() === "v";
    if (open) {
      const item = suggest.flat[cursor.active]?.item;
      const bare = !event.shiftKey && !event.altKey && !event.ctrlKey && !event.metaKey;
      if (bare && cursor.onKeyDown(event)) return;
      if (bare && event.key === "Tab" && item) { event.preventDefault(); choose(cursor.active); return; }
      if (bare && event.key === "ArrowRight" && item?.more) { event.preventDefault(); choose(cursor.active); return; }
      if (bare && (event.key === "ArrowLeft" || event.key === "Backspace") && match?.query === "" && suggest.path.length) { event.preventDefault(); leave(); return; }
      // 结果还没到就按了回车：多半是想选，不该把半个词发出去。
      if (bare && event.key === "Enter" && suggest.busy) { event.preventDefault(); return; }
    }
    onKeyDown?.(event);
    if (event.defaultPrevented) return;
    if (main && !event.altKey && event.key.toLowerCase() === "z") { event.preventDefault(); step(event.shiftKey ? "forward" : "back"); return; }
    if (main && !event.altKey && !event.shiftKey && event.key.toLowerCase() === "y") { event.preventDefault(); step("forward"); return; }
    if (main && !event.altKey && !event.shiftKey && !code && !readOnly && /^[bi]$/i.test(event.key)) { event.preventDefault(); mark(event.key.toLowerCase() === "b" ? "**" : "_"); return; }
    if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    if (offered && (event.key === "Tab" || (event.key === "ArrowRight" && end > 0))) {
      event.preventDefault();
      splice(end, end, offered, "insert");
      onGhostAccept?.();
      return;
    }
    if (event.key === "ArrowUp" || event.key === "ArrowDown") {
      if (turnPage(event.key === "ArrowUp")) event.preventDefault();
    }
  };

  /* ------------------------------------------------ 浏览器的输入事件 */
  const before = useLatest((event: InputEvent) => {
    const kind = event.inputType;
    const node = root.current;
    if (!node || event.isComposing || kind === "insertCompositionText" || kind === "deleteCompositionText") return;
    if (readOnly) { event.preventDefault(); return; }
    // 选区变了的消息会晚到，落笔前先对准。
    const range = at.current = readSelection(node) ?? at.current;
    if (kind === "historyUndo" || kind === "historyRedo") { event.preventDefault(); step(kind === "historyUndo" ? "back" : "forward"); return; }
    if (kind === "insertParagraph" || kind === "insertLineBreak") {
      event.preventDefault();
      const item = code || range.start !== range.end ? undefined : continueList(flatText(now.current), range.start);
      splice(item?.from ?? range.start, range.end, item?.insert ?? "\n", "type");
      return;
    }
    if (kind.startsWith("format") || kind === "insertFromPaste" || kind === "insertFromDrop" || kind === "deleteByDrag" || kind === "deleteByCut") { event.preventDefault(); return; }
    if (kind === "insertText" && range.start !== range.end && event.data !== null) { event.preventDefault(); splice(range.start, range.end, event.data, "type", "type"); return; }
    if (!kind.startsWith("delete")) return;
    event.preventDefault();
    let { start, end } = range;
    const text = flatText(now.current);
    if (start === end) {
      if (kind === "deleteContentBackward") start -= stepLength(text, start, true);
      else if (kind === "deleteContentForward") end += stepLength(text, end, false);
      else {
        const target = event.getTargetRanges()[0];
        if (target) ({ start, end } = rangeOf(node, target));
        if (start === end) {
          if (kind.endsWith("Backward")) start -= /(?:\uFFFC|\S+)?\s*$/.exec(text.slice(0, start))![0].length || 1;
          else end += /^\s*(?:\uFFFC|\S+)?/.exec(text.slice(end))![0].length || 1;
        }
      }
    }
    start = Math.max(0, start);
    end = Math.min(text.length, end);
    if (start < end) splice(start, end, "", "delete", "delete");
  });

  const track = useLatest(() => {
    const node = root.current;
    if (!node || composing.current || document.activeElement !== node) return;
    const range = readSelection(node);
    if (!range || (range.start === at.current.start && range.end === at.current.end)) return;
    undo.current!.seal();
    settle(range);
  });

  // 打字、组词时浏览器先改内容再发事件，事件走到一半就会叫到这里：那一次由事件自己读，别读两遍。标记里面由组件自己画。
  // 剩下的是外面填的。它会打断正在组的词，而浏览器不再说组词结束，所以在这里结束。
  const changed = useLatest((records: MutationRecord[]) => {
    const node = root.current, event = window.event;
    if (!node || (event?.target === node && /input$|^composition/i.test(event.type)) || records.every(({ target }) => inToken(target))) return;
    composing.current = false;
    setBusyTyping(false);
    absorb(true);
  });

  useEffect(() => {
    const node = root.current;
    if (!node) return;
    watch.current = new MutationObserver(records => changed(records));
    watch.current.observe(node, { childList: true, characterData: true, subtree: true });
    const onBefore = (event: Event) => before(event as InputEvent);
    const onSelection = () => track();
    node.addEventListener("beforeinput", onBefore);
    document.addEventListener("selectionchange", onSelection);
    return () => {
      watch.current?.disconnect();
      node.removeEventListener("beforeinput", onBefore);
      document.removeEventListener("selectionchange", onSelection);
    };
  }, [before, track, changed]);

  // 选区盖住的标记也要看得出被选中。
  useLayoutEffect(() => {
    const node = root.current;
    if (!node) return;
    for (const { host } of hosts) {
      const place = positionOf(node, host, 0) - 1;
      host.toggleAttribute("data-chosen", focused && caret.start < caret.end && place >= caret.start && place < caret.end);
    }
  }, [hosts, caret, focused]);

  /* ------------------------------------------------ 剪贴板与拖放 */
  const copy = (event: ClipboardEvent<HTMLDivElement>) => {
    const node = root.current;
    const range = node ? readSelection(node) : undefined;
    if (!range || range.start === range.end) return;
    event.preventDefault();
    const piece = sliceDraft(now.current, range.start, range.end);
    event.clipboardData.setData("text/plain", draftText(piece));
    if (tokensIn(piece).length) event.clipboardData.setData(CLIP, JSON.stringify(piece));
    if (event.type === "cut" && !readOnly) splice(range.start, range.end, "", "delete");
  };
  const paste = (event: ClipboardEvent<HTMLDivElement>) => {
    const node = root.current;
    if (!node) return;
    event.preventDefault();
    event.stopPropagation();
    if (readOnly) return;
    const plain = plainPaste.current;
    plainPaste.current = false;
    const range = readSelection(node) ?? at.current;
    const data = event.clipboardData;
    const text = data.getData("text/plain");
    const files = [...data.files];
    // 表格和文档软件复制文字时会附一张图，这时要的是字；从文件夹复制来的文件，文字只是文件名。
    const named = files.length > 0 && files.every(file => text.includes(file.name));
    if (files.length && onPasteFiles && (!text || named)) { onPasteFiles(files); return; }
    const kept = data.getData(CLIP);
    const marked = kept ? parseDraft(kept) : undefined;
    if (marked) { splice(range.start, range.end, marked, "paste"); return; }
    if (!text) return;
    if (!plain && onPasteText?.(text)) return;
    splice(range.start, range.end, text, "paste");
  };
  const drop = (event: DragEvent<HTMLDivElement>) => {
    if (event.dataTransfer.files.length) return;
    const text = event.dataTransfer.getData("text/plain");
    const node = root.current;
    event.preventDefault();
    if (!text || !node || readOnly) return;
    event.stopPropagation();
    const doc = document as Document & { caretPositionFromPoint?: (x: number, y: number) => { offsetNode: Node; offset: number } | null };
    const point = doc.caretPositionFromPoint?.(event.clientX, event.clientY);
    const range = point ? undefined : document.caretRangeFromPoint?.(event.clientX, event.clientY);
    const target = point ? { node: point.offsetNode, offset: point.offset } : range ? { node: range.startContainer, offset: range.startOffset } : undefined;
    const position = target && node.contains(target.node) ? positionOf(node, target.node, target.offset) : draftLength(now.current);
    node.focus();
    splice(position, position, text, "paste");
  };

  /* ------------------------------------------------ 给外面用的 */
  function focus(where?: "start" | "end") {
    const node = root.current;
    if (!node) return;
    const range = where === "start" ? { start: 0, end: 0 } : where === "end" ? { start: draftLength(now.current), end: draftLength(now.current) } : at.current;
    node.focus({ preventScroll: true });
    writeSelection(node, range.start, range.end);
    settle(range);
  }
  const insert = (content: string | PromptDraft, reason: DraftReason = "insert") => splice(at.current.start, at.current.end, content, reason);
  useImperativeHandle(ref, () => ({
    get element() { return root.current; },
    focus, insert,
    openSource(trigger) {
      focus();
      const text = flatText(now.current).slice(0, at.current.start);
      insert(text === "" || /\s$/.test(text) ? trigger : ` ${trigger}`);
      setClosed("");
    },
    undo: () => step("back"),
    redo: () => step("forward"),
  }));

  const empty = end === 0 && !busyTyping;
  return (
    <>
      <div ref={root} role="textbox" aria-multiline="true" aria-label={label ?? words.editor.label} aria-placeholder={placeholder} aria-readonly={readOnly || undefined} aria-disabled={disabled || undefined}
        aria-invalid={invalid || undefined} aria-describedby={describedBy} aria-autocomplete={sources.length ? "list" : undefined}
        aria-controls={open ? panel : undefined} aria-activedescendant={open && cursor.active >= 0 ? `${panel}-${cursor.active}` : undefined}
        contentEditable={!disabled} suppressContentEditableWarning tabIndex={disabled ? -1 : 0} enterKeyHint={enterHint} spellCheck={code ? false : undefined} autoCapitalize={code ? "off" : undefined}
        data-empty={empty || undefined} data-placeholder={empty ? offered ?? placeholder ?? words.editor.placeholder : undefined}
        data-ghost={!empty ? offered ?? args : undefined} data-takes={offered ? "" : undefined} data-code={code || undefined}
        className={cx("du-prompt-editor", className)} style={{ "--_min": minLines, "--_max": maxLines } as CSSProperties}
        onKeyDown={keys}
        onInput={() => { if (!composing.current) absorb(); }}
        onCompositionStart={() => { composing.current = true; at.current = (root.current && readSelection(root.current)) ?? at.current; setBusyTyping(true); }}
        onCompositionEnd={composed}
        onFocus={() => { setFocused(true); onFocusChange?.(true); }}
        onBlur={() => { setFocused(false); undo.current!.seal(); onFocusChange?.(false); }}
        onCopy={copy} onCut={copy} onPaste={paste}
        onDragStart={event => event.preventDefault()} onDrop={drop} />
      {hosts.map(({ key, host, token }) => createPortal(
        onTokenPress ? <span className="du-prompt-token-press" onClick={event => onTokenPress(token, event.currentTarget)}><TokenChip token={token} /></span> : <TokenChip token={token} />, host, key))}
      <Layer open={open} onClose={() => setClosed(spot)} anchor={panelAnchor ?? root} keep={root} side={panelSide} width="anchor" maxHeight={360} focus="none" sheet={false} role="group">
        <SuggestPanel id={panel} state={suggest} cursor={cursor} onSelect={choose} onLeave={leave} />
      </Layer>
    </>
  );
}
