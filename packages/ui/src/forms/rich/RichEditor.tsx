import { useEffect, useId, useImperativeHandle, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore } from "react";
import type { CSSProperties, FormEvent, KeyboardEvent, ReactNode, Ref } from "react";
import { Button } from "../../foundation/button.tsx";
import { unfoldFiles } from "../../files/drag.ts";
import { writeClipboard, type RootProps } from "../../foundation/utils.ts";
import { composing as isComposing, cx, mod, useEvent } from "../core/base.ts";
import type { Box } from "../../foundation/place.ts";
import { Popup } from "../core/popup.tsx";
import { useWords } from "../core/words.tsx";
import { useControl } from "../field/Field.tsx";
import type { ControlProps } from "../field/Field.tsx";
import { TextField } from "../inputs/Text.tsx";
import { OptionList, useWalk } from "../select/List.tsx";
import { buildRows } from "../select/options.ts";
import type { Option } from "../select/options.ts";
import { fromHtml, fromMarkdown, fromText, looksLikeMarkdown, toHtml, toText } from "./convert.ts";
import { before, caret, copySpan, edges, emptyDoc, isCaret, isMention, isVoid, lengthOf, makeBlock, slicePieces } from "./model.ts";
import type { BlockType, Doc, Mention, Point, Span } from "./model.ts";
import { fenceAt, normalizeLink } from "./rules.ts";
import { RichStore } from "./store.ts";
import { useSuggest } from "./suggest.tsx";
import type { Trigger } from "./suggest.tsx";
import { atEdge, paint, pointFrom, rangeOf, readSpan, readText, rectOf, spoil, writeSpan } from "./surface.ts";
import { MarkTools, RichToolbar, Tool, ToolRow } from "./Toolbar.tsx";
import "../../foundation/input.css";
import "../styles/base.css";
import "../styles/field.css";
import "../styles/select.css";
import "../styles/rich.css";

const own = "application/x-daoris-rich";

export interface RichHandle {
  store: RichStore;
  focus: (where?: "start" | "end") => void;
  insertText: (text: string) => void;
  insertMention: (mention: Mention) => void;
  insertDoc: (doc: Doc) => void;
  clear: () => void;
}

export interface RichEditorProps extends ControlProps, Pick<RootProps, "className" | "style"> {
  /** 打开正文里的一个链接。不给就只能看到地址。 */
  onOpenLink?: (href: string) => void;
  value?: Doc;
  defaultValue?: Doc;
  onChange?: (doc: Doc) => void;
  placeholder?: string;
  /** @、/ 之类的建议 */
  triggers?: readonly Trigger[];
  /** 上方固定的格式栏 */
  toolbar?: boolean | ReactNode;
  /** 选中文字时浮出的格式栏 */
  bubble?: boolean;
  /** 粘贴或拖进来的文件。不给就忽略文件 */
  onFiles?: (files: File[]) => void;
  /** 粘贴的纯文字先问一遍；返回 true 表示已经处理（例如长文本转成附件） */
  onPasteText?: (text: string) => boolean;
  /** enter：回车提交、Shift+回车换行；mod-enter：Ctrl/⌘+回车提交 */
  submitOn?: "enter" | "mod-enter";
  onSubmit?: () => void;
  onKeyDown?: (event: KeyboardEvent<HTMLElement>) => void;
  onFocusChange?: (focused: boolean) => void;
  /** 高度随内容长，在这两个值之间，单位是行 */
  minRows?: number;
  maxRows?: number;
  spellCheck?: boolean;
  autoFocus?: boolean;
  /** 不要自己的边框，由外面的容器画 */
  bare?: boolean;
  /** 正文下方的一行 */
  footer?: ReactNode;
  ref?: Ref<RichHandle>;
}

const languages: Option<string>[] = [
  ["ts", "TypeScript"], ["tsx", "TSX"], ["js", "JavaScript"], ["json", "JSON"], ["html", "HTML"], ["css", "CSS"],
  ["bash", "Shell"], ["powershell", "PowerShell"], ["python", "Python"], ["csharp", "C#"], ["go", "Go"], ["rust", "Rust"], ["java", "Java"],
  ["kotlin", "Kotlin"], ["swift", "Swift"], ["cpp", "C++"], ["c", "C"], ["sql", "SQL"], ["yaml", "YAML"], ["toml", "TOML"], ["xml", "XML"],
  ["markdown", "Markdown"], ["diff", "Diff"], ["dockerfile", "Dockerfile"], ["ruby", "Ruby"], ["php", "PHP"], ["lua", "Lua"],
].map(([value, label]) => ({ value: value!, label: label!, keywords: [value!] }));

const typeKeys: Record<string, BlockType> = { Digit0: "paragraph", Digit1: "heading1", Digit2: "heading2", Digit3: "heading3", KeyC: "code" };
const listKeys: Record<string, BlockType> = { Digit7: "number", Digit8: "bullet", Digit9: "todo", Period: "quote" };

export function RichEditor(props: RichEditorProps) {
  const {
    value, defaultValue, onChange: onValueChange, placeholder = "", triggers = none, toolbar, bubble = true, onFiles, onPasteText, submitOn, onSubmit,
    onKeyDown, onFocusChange, minRows = 4, maxRows = 24, spellCheck = false, autoFocus, bare, footer, className, ref, ...rest
  } = props;
  const words = useWords();
  const control = useControl(rest);
  const [store] = useState(() => new RichStore(value ?? defaultValue ?? emptyDoc()));
  const state = useSyncExternalStore(store.subscribe, store.snapshot, store.snapshot);
  const root = useRef<HTMLDivElement>(null);
  const shell = useRef<HTMLDivElement>(null);
  const composition = useRef<{ block: number; id: string } | null>(null);
  const reading = useRef(false);
  const dragging = useRef(false);
  const plainPaste = useRef(false);
  const [pointer, setPointer] = useState(false);
  const [quiet, setQuiet] = useState(false);
  const [linking, setLinking] = useState<{ span: Span; href: string; text: string; fresh: boolean } | null>(null);
  const [language, setLanguage] = useState<{ block: number; anchor: HTMLElement } | null>(null);
  const still = control.disabled || control.readOnly;
  store.readOnly = still;

  useLayoutEffect(() => {
    store.onDoc = (doc) => onValueChange?.(doc);
  });
  // 外面给了另一份内容（切换草稿、发送后清空、表单复原）
  useLayoutEffect(() => {
    if (value !== undefined && value !== store.state.doc) store.reset(value);
  }, [value, state.doc, store]);

  const draw = useEvent(() => {
    const node = root.current;
    if (!node || composition.current) return;
    const { doc, span, focused } = store.state;
    const active = document.activeElement === node;
    paint(node, doc, {
      words,
      placeholder,
      readOnly: still,
      held: focused && isCaret(span) && isVoid(doc[span.focus.block]) ? span.focus.block : null,
      onToggle: (block) => store.change(block, { done: !store.state.doc[block]?.done }),
      onLanguage: (block, anchor) => setLanguage({ block, anchor }),
    });
    // 选区刚从页面读来，不再写回去，免得打断正在进行的拖选
    if (active && !reading.current) {
      writeSpan(node, span);
      reveal(node, span.focus);
    }
  });
  useLayoutEffect(() => {
    draw();
    return store.subscribe(draw);
  }, [store, draw]);
  useLayoutEffect(draw, [words, placeholder, still, draw]);

  const read = useEvent(() => {
    const node = root.current;
    if (!node || composition.current || document.activeElement !== node) return;
    const span = readSpan(node);
    if (!span) return;
    reading.current = true;
    store.select(span);
    reading.current = false;
  });

  const focus = useEvent((where?: "start" | "end") => {
    const node = root.current;
    if (!node) return;
    if (where) {
      const last = store.state.doc.length - 1;
      store.select(where === "start" ? caret(0, 0) : caret(last, Infinity));
    }
    node.focus({ preventScroll: true });
    writeSpan(node, store.state.span);
    reveal(node, store.state.span.focus);
  });
  useLayoutEffect(() => {
    store.takeFocus = () => focus();
  }, [store, focus]);
  useEffect(() => {
    if (autoFocus) focus("end");
    // 只在出现时
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useImperativeHandle(ref, () => ({
    store,
    focus,
    insertText: (text) => store.insert(text),
    insertMention: (mention) => store.mention(mention),
    insertDoc: (doc) => store.paste(doc),
    clear: () => store.clear(),
  }), [store, focus]);

  const measure = useEvent((from: Point): Box | null => (root.current ? rectOf(root.current, from) : null));
  const suggest = useSuggest(store, state, triggers, measure);

  const openLink = useEvent(() => {
    if (still) return;
    const here = store.linkHere();
    const span = here?.span ?? store.state.span;
    setLinking({ span, href: here?.href ?? "", text: isCaret(span) ? "" : store.textOf(span), fresh: !here });
  });

  /* ---------- 浏览器的输入事件 ---------- */

  const onBeforeInput = useEvent((event: InputEvent) => {
    const kind = event.inputType;
    if (composition.current || kind === "insertCompositionText" || kind === "deleteCompositionText" || kind === "insertFromComposition") return;
    event.preventDefault();
    if (still) return;
    if (kind === "insertReplacementText") {
      // 拼写建议：替换它指的那一段
      const target = event.getTargetRanges()[0];
      const text = event.data ?? event.dataTransfer?.getData("text/plain") ?? "";
      const node = root.current!;
      if (target) {
        document.getSelection()?.setBaseAndExtent(target.startContainer, target.startOffset, target.endContainer, target.endOffset);
        const span = readSpan(node);
        if (span) store.select(span);
      }
      return store.insert(text);
    }
    read();
    switch (kind) {
      case "insertText": return store.type(event.data ?? "");
      case "insertParagraph": return store.enter();
      case "insertLineBreak": return store.newline();
      case "deleteContentBackward": return store.erase("back");
      case "deleteContentForward": return store.erase("forward");
      case "deleteWordBackward": return store.erase("back", "word");
      case "deleteWordForward": return store.erase("forward", "word");
      case "deleteSoftLineBackward":
      case "deleteHardLineBackward": return store.erase("back", "line");
      case "deleteSoftLineForward":
      case "deleteHardLineForward": return store.erase("forward", "line");
      case "deleteByCut":
      case "deleteContent":
      case "deleteEntireSoftLine": return store.remove();
      case "historyUndo": return store.undo();
      case "historyRedo": return store.redo();
      case "formatBold": return store.toggle("bold");
      case "formatItalic": return store.toggle("italic");
      case "formatUnderline": return store.toggle("underline");
      case "formatStrikeThrough": return store.toggle("strike");
      default:
    }
  });

  const onCompositionStart = useEvent(() => {
    const node = root.current!;
    if (still) return;
    read();
    const { span } = store.state;
    const [start, end] = edges(span);
    // 跨段或含提及的选区，浏览器自己删会弄乱结构，先由模型删掉
    const mixed = start.block !== end.block || slicePieces(store.state.doc[start.block]!.pieces, start.offset, end.offset).some(isMention);
    if (!isCaret(span) && mixed) {
      store.remove();
      writeSpan(node, store.state.span);
    }
    const at = store.state.span.focus.block;
    composition.current = { block: at, id: store.state.doc[at]!.id };
    delete (node.children[at] as HTMLElement | undefined)?.dataset.hint;
  });

  const onCompositionEnd = useEvent(() => {
    const node = root.current!;
    const now = composition.current;
    if (!now) return;
    composition.current = null;
    const text = readText(node, now.block);
    const at = readSpan(node)?.focus;
    // 浏览器改过这一段的元素，整段重画
    spoil(node, now.id);
    store.compose(now.block, text, at?.block === now.block ? Math.min(at.offset, text.length) : text.length);
    draw();
  });

  useEffect(() => {
    const node = root.current!;
    node.addEventListener("beforeinput", onBeforeInput);
    node.addEventListener("compositionstart", onCompositionStart);
    node.addEventListener("compositionend", onCompositionEnd);
    document.addEventListener("selectionchange", read);
    const released = () => setPointer(false);
    window.addEventListener("pointerup", released, true);
    window.addEventListener("pointercancel", released, true);
    window.addEventListener("dragend", released, true);
    return () => {
      node.removeEventListener("beforeinput", onBeforeInput);
      node.removeEventListener("compositionstart", onCompositionStart);
      node.removeEventListener("compositionend", onCompositionEnd);
      document.removeEventListener("selectionchange", read);
      window.removeEventListener("pointerup", released, true);
      window.removeEventListener("pointercancel", released, true);
      window.removeEventListener("dragend", released, true);
    };
  }, [onBeforeInput, onCompositionStart, onCompositionEnd, read]);

  /* ---------- 键盘 ---------- */

  const onKey = (event: KeyboardEvent<HTMLDivElement>) => {
    if (isComposing(event) || composition.current) return;
    if (suggest.onKey(event)) return;
    onKeyDown?.(event);
    if (event.defaultPrevented) return;
    read();
    const node = root.current!;
    const { doc, span } = store.state;
    const block = doc[span.focus.block]!;
    const main = mod(event);
    const key = event.key.toLowerCase();
    plainPaste.current = main && event.shiftKey && key === "v";
    const use = (act: () => void) => {
      event.preventDefault();
      act();
    };

    if (event.key === "F10" && event.altKey) {
      const bar = shell.current?.querySelector<HTMLElement>("[role=toolbar] [tabindex='0']");
      return bar ? use(() => bar.focus()) : undefined;
    }
    if (main && key === "a") return use(() => store.selectAll());
    if (still) return;

    if (event.key === "Enter" && onSubmit && submitOn) {
      if (main && !event.shiftKey) return use(onSubmit);
      // 代码块里回车总是换行
      if (submitOn === "enter" && !event.shiftKey && !event.altKey && block.type !== "code") return use(isCaret(span) && fenceAt(doc, span.focus) ? () => store.enter() : onSubmit);
      if (event.shiftKey || event.altKey) return use(() => store.enter());
    }
    if (event.key === "Enter" && main && !event.altKey && !event.shiftKey) return use(() => store.leave());
    if (main && !event.altKey) {
      if (key === "z") return use(() => (event.shiftKey ? store.redo() : store.undo()));
      if (key === "y" && !event.shiftKey) return use(() => store.redo());
      if (!event.shiftKey) {
        if (key === "b") return use(() => store.toggle("bold"));
        if (key === "i") return use(() => store.toggle("italic"));
        if (key === "u") return use(() => store.toggle("underline"));
        if (key === "e") return use(() => store.toggle("code"));
        if (key === "k") return use(openLink);
        if (key === "\\") return use(() => store.clearStyle());
      } else {
        if (key === "x") return use(() => store.toggle("strike"));
        const type = listKeys[event.code];
        if (type) return use(() => store.setType(type));
      }
    }
    if (main && event.altKey && typeKeys[event.code]) return use(() => store.setType(typeKeys[event.code]!));
    if (event.key === "Tab" && !main && !event.altKey) {
      if (block.type === "code" && isCaret(span) && !event.shiftKey) return use(() => store.insert("  "));
      if (/^(?:bullet|number|todo)$/.test(block.type)) return use(() => store.indent(event.shiftKey ? -1 : 1));
      return;
    }
    if (event.altKey && !main && (event.key === "ArrowUp" || event.key === "ArrowDown")) {
      return use(() => store.move(event.key === "ArrowUp" ? -1 : 1));
    }

    const at = span.focus;
    if (isVoid(block) && isCaret(span)) {
      if (event.key === "ArrowUp" || event.key === "ArrowLeft") return use(() => at.block > 0 && store.select(caret(at.block - 1, Infinity)));
      if (event.key === "ArrowDown" || event.key === "ArrowRight") {
        return use(() => (at.block < doc.length - 1 ? store.select(caret(at.block + 1, 0)) : store.below()));
      }
      if (event.key === "Backspace") return use(() => store.erase("back"));
      if (event.key === "Delete") return use(() => store.erase("forward"));
      if (event.key === "Enter") return use(() => store.enter());
      // 选着图片打字：先在下面开一段，字落到那里
      if (event.key.length === 1 && !main) store.edit({ doc: [...doc.slice(0, at.block + 1), makeBlock(), ...doc.slice(at.block + 1)], span: caret(at.block + 1, 0) });
      return;
    }
    if (main || event.altKey) return;
    if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
      const way = event.key === "ArrowLeft" ? -1 : 1;
      if (!event.shiftKey && !isCaret(span)) return;
      const near = slicePieces(block.pieces, way < 0 ? at.offset - 1 : at.offset, way < 0 ? at.offset : at.offset + 1)[0];
      const edge = way < 0 ? at.offset === 0 : at.offset === lengthOf(block);
      const beside = doc[at.block + way];
      const inner = slicePieces(block.pieces, way < 0 ? at.offset : at.offset - 1, way < 0 ? at.offset + 1 : at.offset)[0];
      // 提及两旁有看不见的占位字，交给浏览器会多走一步
      let to: Point | null = null;
      if (near && isMention(near)) to = { block: at.block, offset: at.offset + way };
      else if (edge && beside && (isVoid(beside) || (inner && isMention(inner)))) to = { block: at.block + way, offset: way < 0 ? Infinity : 0 };
      if (to) {
        const target = to;
        use(() => store.select(event.shiftKey ? { anchor: span.anchor, focus: target } : { anchor: target, focus: target }));
      }
      return;
    }
    if ((event.key === "ArrowUp" || event.key === "ArrowDown") && !event.shiftKey && isCaret(span)) {
      const way = event.key === "ArrowUp" ? -1 : 1;
      const beside = doc[at.block + way];
      if (beside && isVoid(beside) && atEdge(node, at, way < 0 ? "up" : "down")) return use(() => store.select(caret(at.block + way, 0)));
      if (!beside && way > 0 && block.type !== "paragraph" && lengthOf(block) && atEdge(node, at, "down")) return use(() => store.below());
    }
  };

  /* ---------- 剪贴板与拖放 ---------- */

  const carry = (data: DataTransfer) => {
    const part = copySpan(store.state.doc, store.state.span);
    data.setData("text/plain", part.length === 1 && part[0]!.type !== "todo" ? store.textOf(store.state.span) : toText(part));
    data.setData("text/html", toHtml(part));
    data.setData(own, JSON.stringify(part));
  };
  const bring = (data: DataTransfer, plain: boolean) => {
    const { doc, span } = store.state;
    const text = data.getData("text/plain");
    const html = data.getData("text/html");
    const files = [...data.files];
    // 从表格软件复制时同时带着图片，有文字就以文字为准
    if (files.length && (!text || !html)) return onFiles?.(files);
    if (text && onPasteText?.(text)) return;
    if (doc[edges(span)[0].block]?.type === "code" || plain) return text ? store.paste(fromText(text)) : undefined;
    const mine = data.getData(own);
    if (mine) {
      try {
        const kept = JSON.parse(mine) as Doc;
        if (Array.isArray(kept) && kept.every((block) => Array.isArray(block.pieces))) return store.paste(kept);
      } catch {
        // 不是自己的内容，按普通的来
      }
    }
    const single = text.trim();
    const href = /^(?:https?:\/\/|mailto:)\S+$/.test(single) ? normalizeLink(single) : null;
    if (href) return store.pasteLink(single, href);
    const editor = data.getData("vscode-editor-data");
    if (editor && text.includes("\n")) {
      const mode = /"mode"\s*:\s*"([\w+#-]+)"/.exec(editor)?.[1];
      return store.paste([makeBlock("code", [{ text: text.replace(/\r\n?/g, "\n").replace(/\n$/, "") }], mode ? { language: mode } : {})]);
    }
    if (html) return store.paste(fromHtml(html));
    if (text) store.paste(looksLikeMarkdown(text) ? fromMarkdown(text) : fromText(text));
  };

  /* ---------- 浮层 ---------- */

  const [start, end] = edges(state.span);
  const chosen = !isCaret(state.span);
  const lively = state.focused && !pointer && !still && !linking && !quiet;
  const showBubble = bubble && lively && chosen && state.doc.slice(start.block, end.block + 1).some((block) => !isVoid(block) && block.type !== "code");
  const link = !chosen && lively && !suggest.open ? store.linkHere() : null;
  useEffect(() => setQuiet(false), [start.block, start.offset, end.block, end.offset]);

  // 填链接时正文失去焦点，用浏览器的高亮把选中的字继续标出来
  useEffect(() => {
    const marks = (CSS as typeof CSS & { highlights?: Map<string, unknown> }).highlights;
    if (!linking || !marks || !root.current || typeof Highlight === "undefined") return;
    const [from, to] = edges(linking.span);
    const range = rangeOf(root.current, from, to);
    if (range) marks.set("du-forms-held", new Highlight(range));
    return () => {
      marks.delete("du-forms-held");
    };
  }, [linking]);

  const size = { "--du-forms-min-rows": minRows, "--du-forms-max-rows": maxRows } as CSSProperties;
  return (
    <div
      ref={shell}
      className={cx("du-forms-rich", bare ? "is-bare" : "du-foundation-field du-forms-frame is-multiline", control.disabled && "is-disabled", control.readOnly && "is-readonly", className)}
      data-size={control.size}
      data-tone={control.tone}
      style={{ ...size, ...props.style }}
      onFocus={() => {
        if (store.state.focused) return;
        store.setFocused(true);
        onFocusChange?.(true);
      }}
      onBlur={(event) => {
        if (event.currentTarget.contains(event.relatedTarget)) return;
        store.setFocused(false);
        onFocusChange?.(false);
      }}
    >
      {toolbar === true ? <RichToolbar store={store} onLink={openLink} /> : toolbar || null}
      <div
        {...control.region}
        {...suggest.aria}
        ref={root}
        role="textbox"
        aria-multiline="true"
        aria-label={control.region["aria-label"] ?? (control.region["aria-labelledby"] ? undefined : words.editor)}
        aria-required={control.required || undefined}
        aria-disabled={control.disabled || undefined}
        aria-readonly={control.readOnly || undefined}
        contentEditable={!still}
        suppressContentEditableWarning
        spellCheck={spellCheck}
        tabIndex={control.disabled ? -1 : 0}
        className="du-forms-prose is-editable du-forms-scroll"
        onKeyDown={onKey}
        onInput={(event: FormEvent) => {
          // 少数情况浏览器不发 beforeinput 就改了内容：以模型为准重画
          if (!composition.current && !(event.nativeEvent as InputEvent).isComposing) {
            const at = store.state.doc[store.state.span.focus.block];
            if (at && root.current) spoil(root.current, at.id);
            draw();
          }
        }}
        onPointerDown={() => setPointer(true)}
        onMouseDown={(event) => {
          const target = event.target as HTMLElement;
          const held = target.closest<HTMLElement>("[data-type=divider],[data-type=picture]");
          const node = event.currentTarget;
          if (held && node.contains(held)) {
            event.preventDefault();
            node.focus({ preventScroll: true });
            return store.select(caret([...node.children].indexOf(held), 0));
          }
          const last = node.lastElementChild?.getBoundingClientRect();
          if (target === node && last && event.clientY > last.bottom && !still && store.below()) {
            event.preventDefault();
            node.focus({ preventScroll: true });
          }
        }}
        onClick={(event) => {
          const target = (event.target as HTMLElement).closest?.("a[href]");
          if (target && (mod(event) || still)) {
            event.preventDefault();
            props.onOpenLink?.(target.getAttribute("href")!);
          } else if (target) event.preventDefault();
          // 连点三下选中整段，不把下一段的开头也带上
          if (event.detail >= 3) {
            const at = store.state.span.anchor.block;
            store.select({ anchor: { block: at, offset: 0 }, focus: { block: at, offset: Infinity } });
            if (root.current) writeSpan(root.current, store.state.span);
          }
        }}
        onCopy={(event) => {
          read();
          if (isCaret(store.state.span) && !isVoid(store.state.doc[store.state.span.focus.block])) return;
          event.preventDefault();
          carry(event.clipboardData);
        }}
        onCut={(event) => {
          read();
          const held = isVoid(store.state.doc[store.state.span.focus.block]);
          if (isCaret(store.state.span) && !held) return;
          event.preventDefault();
          carry(event.clipboardData);
          if (still) return;
          if (held && isCaret(store.state.span)) store.erase("back");
          else store.remove();
        }}
        onPaste={(event) => {
          event.preventDefault();
          event.stopPropagation();
          if (still) return;
          read();
          bring(event.clipboardData, plainPaste.current);
          plainPaste.current = false;
        }}
        onDragStart={(event) => {
          dragging.current = true;
          carry(event.dataTransfer);
          event.dataTransfer.effectAllowed = "copyMove";
        }}
        onDragEnd={() => {
          dragging.current = false;
        }}
        onDragOver={(event) => {
          if (still || (event.dataTransfer.types.includes("Files") && !onFiles)) return;
          event.preventDefault();
        }}
        onDrop={(event) => {
          event.preventDefault();
          if (still) return;
          if (event.dataTransfer.files.length) {
            if (onFiles) {
              event.stopPropagation();
              void unfoldFiles(event.dataTransfer).then((files) => files.length && onFiles(files));
            }
            return;
          }
          const point = pointFrom(event.currentTarget, event.clientX, event.clientY);
          if (!point) return;
          event.currentTarget.focus({ preventScroll: true });
          if (dragging.current && !(event.ctrlKey || (event.altKey && !event.ctrlKey))) store.drag({ ...point, offset: Math.min(point.offset, lengthOf(store.state.doc[point.block])) });
          else {
            const [from, to] = edges(store.state.span);
            if (dragging.current && !before(point, from) && !before(to, point)) return;
            store.select({ anchor: point, focus: point });
            bring(event.dataTransfer, false);
          }
          dragging.current = false;
        }}
      />
      {footer ? <div className="du-forms-frame-foot">{footer}</div> : null}

      {suggest.layer}

      <Popup
        open={showBubble}
        onClose={() => setQuiet(true)}
        anchor={() => (root.current ? visible(root.current, rectOf(root.current, start, end)) : null)}
        placement="top"
        gap={8}
        className="du-forms-bubble-tools"
      >
        <ToolRow label={words.toolbar} onLeave={() => focus()}>
          <MarkTools store={store} onLink={openLink} />
        </ToolRow>
      </Popup>

      <Popup
        open={link !== null}
        onClose={() => setQuiet(true)}
        anchor={() => (root.current && link ? visible(root.current, rectOf(root.current, link.span.anchor, link.span.focus)) : null)}
        placement="bottom-start"
        className="du-forms-link-card"
      >
        {link ? (
          <>
            <a href={link.href} target="_blank" rel="noreferrer noopener" tabIndex={-1} title={link.href}>{link.href.replace(/^https?:\/\//, "")}</a>
            <Tool icon="edit" label={words.editLink} onClick={openLink} />
            <Tool icon="copy" label={words.copy} onClick={() => void writeClipboard(link.href)} />
            <Tool icon="unlink" label={words.removeLink} onClick={() => store.link(null)} />
            {props.onOpenLink && <Tool icon="external" label={words.openLink} onClick={() => props.onOpenLink!(link.href)} />}
          </>
        ) : null}
      </Popup>

      {linking ? (
        <LinkForm
          {...linking}
          anchor={() => (root.current ? visible(root.current, rectOf(root.current, edges(linking.span)[0], edges(linking.span)[1])) : null)}
          onClose={() => {
            setLinking(null);
            focus();
          }}
          onApply={(href, text) => {
            store.select(linking.span);
            store.link(href, text);
            setLinking(null);
            focus();
          }}
        />
      ) : null}

      {language ? (
        <LanguagePicker
          anchor={language.anchor}
          value={state.doc[language.block]?.language ?? ""}
          onClose={() => {
            setLanguage(null);
            focus();
          }}
          onSelect={(next) => {
            store.change(language.block, { language: next || undefined });
            setLanguage(null);
            focus();
          }}
        />
      ) : null}
    </div>
  );
}
const none: readonly Trigger[] = [];

/** 选区滚出可见区域时，浮层贴着可见的那一边 */
function visible(root: HTMLElement, rect: DOMRect | null): DOMRect | null {
  if (!rect) return null;
  const area = root.getBoundingClientRect();
  const top = Math.min(Math.max(rect.top, area.top), area.bottom);
  const bottom = Math.min(Math.max(rect.bottom, area.top), area.bottom);
  return new DOMRect(rect.left, top, rect.width, Math.max(0, bottom - top));
}

/** 光标跑出可见区域时滚回来 */
function reveal(root: HTMLElement, at: Point): void {
  if (root.scrollHeight <= root.clientHeight) return;
  const here = rectOf(root, at);
  if (!here) return;
  const area = root.getBoundingClientRect();
  if (here.top < area.top + 6) root.scrollTop -= area.top + 6 - here.top;
  else if (here.bottom > area.bottom - 6) root.scrollTop += here.bottom - area.bottom + 6;
}

function LinkForm({ href, text, fresh, anchor, onClose, onApply }: {
  href: string;
  text: string;
  fresh: boolean;
  anchor: () => Box | null;
  onClose: () => void;
  onApply: (href: string | null, text: string) => void;
}) {
  const words = useWords();
  const [address, setAddress] = useState(href);
  const [label, setLabel] = useState(text);
  const [wrong, setWrong] = useState(false);
  const note = useId();
  const apply = () => {
    if (!address.trim()) return fresh ? onClose() : onApply(null, label);
    const safe = normalizeLink(address);
    if (safe) onApply(safe, label);
    else setWrong(true);
  };
  return (
    <Popup open onClose={onClose} anchor={anchor} focus="first" role="dialog" label={fresh ? words.link : words.editLink} width={320} className="du-forms-link-form">
      <div
        // 不用 form：编辑器可能就在一张表单里，表单不能套表单
        onKeyDown={(event) => {
          if (event.key !== "Enter" || isComposing(event)) return;
          event.preventDefault();
          event.stopPropagation();
          apply();
        }}
      >
        <TextField
          aria-label={words.linkAddress}
          aria-describedby={wrong ? note : undefined}
          data-autofocus=""
          size="sm"
          placeholder="https://"
          value={address}
          invalid={wrong}
          onChange={(next) => {
            setAddress(next);
            setWrong(false);
          }}
        />
        {text.includes("\n") ? null : <TextField aria-label={words.linkText} size="sm" placeholder={words.linkText} value={label} onChange={setLabel} />}
        {wrong ? <p id={note} role="alert" className="du-forms-note" data-tone="danger">{words.linkInvalid}</p> : null}
        <div className="du-forms-link-acts">
          {fresh ? null : <Button size="sm" onClick={() => onApply(null, label)}>{words.removeLink}</Button>}
          <Button size="sm" variant="solid" onClick={apply}>{words.apply}</Button>
        </div>
      </div>
    </Popup>
  );
}

function LanguagePicker({ anchor, value, onClose, onSelect }: { anchor: HTMLElement; value: string; onClose: () => void; onSelect: (value: string) => void }) {
  const words = useWords();
  const id = useId();
  const [query, setQuery] = useState("");
  const options = useMemo(() => [{ value: "", label: words.plainText }, ...languages], [words]);
  const rows = useMemo(() => buildRows(options, query), [options, query]);
  const walk = useWalk(rows, { id, reset: query, start: (row) => !query && row.kind === "option" && row.option.value === value });
  return (
    <Popup open onClose={onClose} anchor={() => anchor.getBoundingClientRect()} placement="bottom-end" focus="first" width={200} maxHeight={280} className="du-forms-picker">
      <div className="du-forms-picker-search">
        <input
          role="combobox"
          data-autofocus
          aria-expanded
          aria-controls={id}
          aria-activedescendant={walk.active >= 0 ? walk.rowId(walk.active) : undefined}
          aria-label={words.codeLanguage}
          placeholder={words.codeLanguage}
          value={query}
          onChange={(event) => setQuery(event.target.value)}
          onKeyDown={(event) => {
            if (isComposing(event)) return;
            if (event.key === "Enter" || event.key === "Tab") {
              event.preventDefault();
              if (walk.row?.kind === "option") onSelect(walk.row.option.value);
            } else walk.onKey(event);
          }}
        />
      </div>
      <OptionList
        walk={walk}
        source={{ options, state: "ready", retry: () => undefined, more: () => undefined }}
        query={query}
        picked={(one) => one === value}
        onSelect={(row) => {
          if (row.kind === "option") onSelect(row.option.value);
        }}
      />
    </Popup>
  );
}
