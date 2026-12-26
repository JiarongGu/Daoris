import { useCallback, useEffect, useRef, useState, type HTMLAttributes, type RefObject } from "react";
import { announce } from "../../foundation/announce.ts";
import { IconButton } from "../../foundation/button.tsx";
import type { IconSource } from "../../foundation/icon.tsx";
import { useLatest, useRoving } from "../../foundation/hooks.ts";
import { commandKey, cx, writeClipboard, type RootProps } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { describeRange, indexElement, rangeOf, resolveAnchor } from "../core/anchor.ts";
import type { TextAnchor } from "../core/anchor.ts";
import { paint, scrollerOf, selectionBox, viewOf } from "../core/dom.ts";
import { highlightTones } from "../core/people.ts";
import type { HighlightTone } from "../core/people.ts";
import { Popup } from "../parts/popup.tsx";
import { useDocumentWords } from "../words.tsx";
import "./selection.css";

export interface TextSelection {
  anchor: TextAnchor;
  text: string;
  range: Range;
  /** 从后往前选的。工具条放在手停下的那一头。 */
  backward: boolean;
}

/**
 * 读者在 root 里选中的文字。
 * 拖选时等松手才给，键盘选字时等停一下才给，中途不闪。
 */
export function useTextSelection(root: RefObject<HTMLElement | null>, enabled = true): [TextSelection | undefined, () => void] {
  const [selected, setSelected] = useState<TextSelection>();
  useEffect(() => {
    if (!enabled) { setSelected(undefined); return; }
    let down = false;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const read = () => {
      const node = root.current;
      const selection = window.getSelection();
      if (!node || !selection || selection.rangeCount === 0 || selection.isCollapsed || !(node.contains(selection.anchorNode) || node.contains(selection.focusNode))) {
        setSelected(undefined);
        return;
      }
      const range = selection.getRangeAt(0).cloneRange();
      const anchor = describeRange(node, range);
      if (!anchor) { setSelected(undefined); return; }
      const backward = range.startContainer === selection.focusNode && range.startOffset === selection.focusOffset;
      setSelected((old) => (old && old.text === anchor.quote && old.anchor.start.block === anchor.start.block && old.anchor.start.offset === anchor.start.offset ? old : { anchor, text: anchor.quote, range, backward }));
    };
    const soon = (after: number) => { clearTimeout(timer); timer = setTimeout(read, after); };
    const onChange = () => {
      if (window.getSelection()?.isCollapsed !== false) { clearTimeout(timer); setSelected(undefined); } else if (!down) soon(220);
    };
    const onDown = (event: PointerEvent) => { if (event.target instanceof Node && root.current?.contains(event.target)) down = true; };
    const onUp = () => { if (down) { down = false; soon(10); } };
    document.addEventListener("selectionchange", onChange);
    document.addEventListener("pointerdown", onDown, true);
    document.addEventListener("pointerup", onUp, true);
    document.addEventListener("pointercancel", onUp, true);
    return () => {
      clearTimeout(timer);
      document.removeEventListener("selectionchange", onChange);
      document.removeEventListener("pointerdown", onDown, true);
      document.removeEventListener("pointerup", onUp, true);
      document.removeEventListener("pointercancel", onUp, true);
    };
  }, [root, enabled]);
  const clear = useCallback(() => { window.getSelection()?.removeAllRanges(); setSelected(undefined); }, []);
  return [selected, clear];
}

/** 正在写批注的那一段。焦点进了输入框，选区会消失，用淡色留住它。 */
export function useDraftHighlight(root: RefObject<HTMLElement | null>, anchor: TextAnchor | undefined): void {
  useEffect(() => {
    const node = root.current;
    if (!node || !anchor) return;
    const place = resolveAnchor(indexElement(node), anchor);
    const range = place && rangeOf(node, place.spans);
    return range ? paint("du-documents-pending", [range]) : undefined;
  }, [root, anchor]);
}

export interface SelectionAction {
  id: string;
  label: string;
  icon: IconSource;
  onSelect: (selection: TextSelection) => void;
  shortcut?: string;
}

export interface SelectionToolbarProps extends Omit<HTMLAttributes<HTMLDivElement>, "onCopy"> {
  root: RefObject<HTMLElement | null>;
  enabled?: boolean;
  /** 划线。给了它才有那排颜色。 */
  onHighlight?: ((selection: TextSelection, tone: HighlightTone) => void) | undefined;
  onComment?: ((selection: TextSelection) => void) | undefined;
  onSuggest?: ((selection: TextSelection) => void) | undefined;
  /** 带到对话里去问。 */
  onQuote?: ((selection: TextSelection) => void) | undefined;
  /** 复制总是有；这里可以换成自己的写法，例如附上出处。 */
  onCopy?: ((selection: TextSelection) => string) | undefined;
  /** 应用自己的事，排在后面。 */
  actions?: readonly SelectionAction[] | undefined;
}

/**
 * 选中文字后出现的工具条。
 * 不抢焦点；Alt 加 F10 走进来，方向键移动，Escape 放下选区。
 */
export function SelectionToolbar({ root, enabled = true, onHighlight, onComment, onSuggest, onQuote, onCopy, actions = [], className, ...rest }: SelectionToolbarProps) {
  const words = useDocumentWords();
  const common = useWords();
  const [selection, clear] = useTextSelection(root, enabled);
  const bar = useRef<HTMLDivElement>(null);
  const roving = useRoving({ selector: "button" });
  const done = (act: ((selection: TextSelection) => void) | undefined) => {
    if (!selection || !act) return;
    act(selection);
    clear();
  };
  const copy = () => {
    if (!selection) return;
    void writeClipboard(onCopy?.(selection) ?? selection.text).then((ok) => announce(ok ? common.copied : common.copyFailed, ok ? "polite" : "assertive"));
    clear();
  };

  const onKey = useLatest((event: KeyboardEvent) => {
    if (!selection || event.isComposing) return;
    if (event.altKey && event.key === "F10") {
      event.preventDefault();
      bar.current?.querySelector("button")?.focus();
      return;
    }
    if (!commandKey(event) || !event.altKey || event.shiftKey) return;
    // 按住 Alt 时有的键盘布局会打出别的字，所以认键位
    const act = event.code === "KeyM" ? onComment : event.code === "KeyH" ? onHighlight && ((chosen: TextSelection) => onHighlight(chosen, "yellow")) : event.code === "KeyE" ? onSuggest : event.code === "KeyQ" ? onQuote : undefined;
    if (!act) return;
    event.preventDefault();
    done(act);
  });
  const active = selection !== undefined;
  useEffect(() => {
    if (!active) return;
    const listener = (event: KeyboardEvent) => { onKey(event); };
    document.addEventListener("keydown", listener);
    return () => document.removeEventListener("keydown", listener);
  }, [active, onKey]);

  if (!selection) return null;
  const box = () => {
    const node = root.current;
    const line = selectionBox(selection.range, !selection.backward);
    if (!node || !line) return undefined;
    const view = viewOf(scrollerOf(node));
    return line.top + line.height < view.top || line.top > view.bottom ? undefined : line;
  };
  let first = true;
  const stop = () => { const index = first ? 0 : -1; first = false; return index; };
  return (
    <Popup {...rest} anchor={box} within={root.current} side={selection.backward ? "top" : "bottom"} align="center" gap={8} stay onClose={clear} className={cx("du-documents-selection", className)}>
      <div ref={bar} role="toolbar" aria-label={words.selection} onMouseDown={(event) => event.preventDefault()} onKeyDown={roving}>
        {onHighlight && (
          <span className="du-documents-swatches" role="group" aria-label={words.highlight}>
            {highlightTones.map((tone) => (
              <button key={tone} type="button" className="du-documents-swatch" data-tone={tone} tabIndex={stop()} title={words.highlightIn(words.tones[tone])} aria-label={words.highlightIn(words.tones[tone])} onClick={() => done((chosen) => onHighlight(chosen, tone))} />
            ))}
          </span>
        )}
        {onComment && <IconButton size="sm" icon="chat" label={words.comment} shortcut="Mod+Alt+M" tabIndex={stop()} onClick={() => done(onComment)} />}
        {onSuggest && <IconButton size="sm" icon="edit" label={words.suggest} shortcut="Mod+Alt+E" tabIndex={stop()} onClick={() => done(onSuggest)} />}
        {onQuote && <IconButton size="sm" icon="quote" label={words.quote} shortcut="Mod+Alt+Q" tabIndex={stop()} onClick={() => done(onQuote)} />}
        <IconButton size="sm" icon="copy" label={common.copy} tabIndex={stop()} onClick={copy} />
        {actions.map((action) => <IconButton key={action.id} size="sm" icon={action.icon} label={action.label} shortcut={action.shortcut} tabIndex={stop()} onClick={() => done(action.onSelect)} />)}
      </div>
    </Popup>
  );
}

export interface HighlightSwatchesProps extends RootProps<HTMLSpanElement> {
  value?: HighlightTone | undefined;
  onChange: (tone: HighlightTone) => void;
}

/** 换划线的颜色。 */
export function HighlightSwatches({ value, onChange, className, style, ref }: HighlightSwatchesProps) {
  const words = useDocumentWords();
  const roving = useRoving({ selector: "button", onMove: (element) => element.click() });
  return (
    <span style={style} ref={ref} className={cx("du-documents-swatches", className)} role="radiogroup" aria-label={words.highlight} onKeyDown={roving}>
      {highlightTones.map((tone, at) => (
        <button key={tone} type="button" role="radio" aria-checked={tone === value} className="du-documents-swatch" data-tone={tone} tabIndex={tone === value || (value === undefined && at === 0) ? 0 : -1} title={words.tones[tone]} aria-label={words.tones[tone]} onClick={() => onChange(tone)} />
      ))}
    </span>
  );
}
