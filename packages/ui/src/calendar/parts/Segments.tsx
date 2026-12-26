/*
  分段输入：年、月、日、时、分各占一格，直接敲数字，敲满自动去下一格。
  焦点落在不可编辑的格子上，输入法不会介入，中文状态下也能直接敲。
*/
import { useCalendarWords } from "../words.ts";
import { useRef, type KeyboardEvent } from "react";
import { isComposing } from "./hooks.ts";
import "../styles/base.css";

export type NumberSegment = {
  kind: "number";
  key: string;
  label: string;
  value: number | null;
  min: number;
  max: number;
  /** 敲满几位就去下一格 */
  digits: number;
  placeholder: string;
  /** 上下键每次走多少，会对齐到它的倍数 */
  step?: number;
  /** PageUp 和 PageDown 每次走多少 */
  page?: number;
  /** 空着时按上下键从哪里开始 */
  initial?: number;
  /** 读屏时说的话 */
  spoken?: string;
  /** 不补零 */
  plain?: boolean;
};
export type ChoiceSegment = {
  kind: "choice"; key: string; label: string; value: number | null; options: readonly string[]; keys?: Record<string, number>;
};
export type TextSegment = { kind: "text"; text: string };
export type Segment = NumberSegment | ChoiceSegment | TextSegment;

export type SegmentsProps = {
  segments: Segment[];
  label: string;
  onInput: (key: string, value: number | null) => void;
  /** 粘贴进来的文字。能用就返回 true */
  onPaste?: (text: string) => boolean;
  /** 复制时放进剪贴板的文字 */
  copyText?: string;
  /** Alt+↓ 打开浮层 */
  onOpen?: () => void;
  disabled?: boolean;
  readOnly?: boolean;
  invalid?: boolean;
  required?: boolean;
  describedBy?: string;
};

/** 离得最近的外框里所有可以落焦点的格子，区间的两头因此连成一串。 */
export function segmentNodes(node: Element): HTMLElement[] {
  const root = node.closest("[data-segments]") ?? node;
  return [...root.querySelectorAll<HTMLElement>("[data-segment]")];
}

function moveFocus(node: HTMLElement, step: number): boolean {
  const nodes = segmentNodes(node);
  const next = nodes[nodes.indexOf(node) + step];
  next?.focus();
  return !!next;
}

export function DigitSegments(props: SegmentsProps) {
  const w = useCalendarWords();
  const { segments, label, onInput, onPaste, copyText, onOpen, disabled, readOnly, invalid, required, describedBy } = props;
  // 正在敲的那一格已经敲了哪些数字。换一格就重新数。
  const typed = useRef({ key: "", digits: "" });

  const type = (node: HTMLElement, segment: NumberSegment, digit: string) => {
    const before = typed.current.key === segment.key ? typed.current.digits : "";
    let digits = before + digit;
    if (digits.length > segment.digits || Number(digits) > segment.max) digits = digit;
    typed.current = { key: segment.key, digits };
    onInput(segment.key, Number(digits));
    // 再敲一位一定超出上限时，也算敲满了：月份敲 3 就去日。
    if (digits.length >= segment.digits || Number(digits) * 10 > segment.max) {
      typed.current = { key: "", digits: "" };
      moveFocus(node, 1);
    }
  };

  const nudge = (segment: NumberSegment, count: number) => {
    const { min, max, step = 1 } = segment;
    if (segment.value === null) { onInput(segment.key, segment.initial ?? min); return; }
    const size = Math.abs(count) * step;
    let next = count > 0
      ? Math.floor(segment.value / step) * step + size
      : Math.ceil(segment.value / step) * step - size;
    // 走过头就绕回另一端，年份这类很长的范围停在边上。
    if (next > max) next = max - min > 200 ? max : min;
    if (next < min) next = max - min > 200 ? min : Math.floor(max / step) * step;
    onInput(segment.key, next);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLElement>, segment: NumberSegment | ChoiceSegment) => {
    if (disabled || isComposing(event)) return;
    const node = event.currentTarget;
    const { key } = event;
    if (event.altKey && key === "ArrowDown") { event.preventDefault(); onOpen?.(); return; }
    if (event.ctrlKey || event.metaKey || event.altKey) return;
    if (key === "ArrowLeft" || key === "ArrowRight") {
      event.preventDefault();
      moveFocus(node, key === "ArrowLeft" ? -1 : 1);
      return;
    }
    if (readOnly) return;
    const reset = () => { typed.current = { key: "", digits: "" }; };
    if (key === "Backspace" || key === "Delete") {
      event.preventDefault();
      if (segment.value === null) { if (key === "Backspace") moveFocus(node, -1); return; }
      const digits = segment.kind === "number" && key === "Backspace" ? String(segment.value).slice(0, -1) : "";
      typed.current = { key: segment.key, digits };
      onInput(segment.key, digits ? Number(digits) : null);
      return;
    }
    if (segment.kind === "choice") {
      const chosen = segment.keys?.[key.toLowerCase()];
      if (chosen !== undefined) { event.preventDefault(); onInput(segment.key, chosen); moveFocus(node, 1); return; }
      if (key === "ArrowUp" || key === "ArrowDown" || key === " ") {
        event.preventDefault();
        const size = segment.options.length;
        onInput(segment.key, segment.value === null ? 0 : (segment.value + (key === "ArrowUp" ? size - 1 : 1)) % size);
      }
      return;
    }
    if (/^\d$/.test(key)) { event.preventDefault(); type(node, segment, key); return; }
    if (/^[-/.:,年月日时分点 ]$/.test(key)) { event.preventDefault(); reset(); moveFocus(node, 1); return; }
    const moves: Record<string, () => void> = {
      ArrowUp: () => nudge(segment, 1),
      ArrowDown: () => nudge(segment, -1),
      PageUp: () => nudge({ ...segment, step: segment.page ?? segment.step }, 1),
      PageDown: () => nudge({ ...segment, step: segment.page ?? segment.step }, -1),
      Home: () => onInput(segment.key, segment.min),
      End: () => onInput(segment.key, segment.max),
    };
    if (moves[key]) { event.preventDefault(); reset(); moves[key](); }
  };

  return (
    <span className="du-calendar-segments" role="group" aria-label={label}
      onCopy={(event) => {
        if (!copyText) return;
        event.preventDefault();
        event.clipboardData.setData("text/plain", copyText);
      }}
      onPaste={(event) => {
        if (disabled || readOnly || !onPaste) return;
        event.preventDefault();
        onPaste(event.clipboardData.getData("text/plain"));
      }}>
      {segments.map((segment, index) => {
        if (segment.kind === "text") return <span key={`text-${index}`} aria-hidden="true" className="du-calendar-segment-text">{segment.text}</span>;
        const empty = segment.value === null;
        const shown = empty
          ? (segment.kind === "number" ? segment.placeholder : segment.options[0])
          : segment.kind === "choice" ? segment.options[segment.value!]
            : segment.plain ? String(segment.value) : String(segment.value).padStart(segment.digits, "0");
        return (
          <span key={segment.key} data-segment={segment.key} data-empty={empty || undefined} className="du-calendar-segment" role="spinbutton"
            tabIndex={disabled ? undefined : 0} aria-label={segment.label} aria-valuenow={segment.value ?? undefined}
            aria-valuemin={segment.kind === "number" ? segment.min : 0}
            aria-valuemax={segment.kind === "number" ? segment.max : segment.options.length - 1}
            aria-valuetext={empty ? w.empty : segment.kind === "number" ? segment.spoken ?? `${segment.value}` : shown}
            aria-disabled={disabled || undefined} aria-readonly={readOnly || undefined} aria-invalid={invalid || undefined}
            aria-required={required || undefined} aria-describedby={describedBy}
            onFocus={() => { typed.current = { key: "", digits: "" }; }}
            onKeyDown={(event) => onKeyDown(event, segment)}>
            {shown}
          </span>
        );
      })}
    </span>
  );
}
