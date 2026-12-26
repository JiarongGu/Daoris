import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useRef, useState } from "react";
import type { Ref } from "react";
import { Shortcut } from "../../foundation/Shortcut.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { IconButton } from "../../foundation/Button.tsx";
import { clamp, cx, halfWidth, isMac, useControlled, useEvent } from "../core/base.ts";
import type { ValueChange } from "../core/base.ts";
import { Popup } from "../core/Popup.tsx";
import { useWords } from "../core/words.tsx";
import { useControl } from "../field/Field.tsx";
import type { ControlProps } from "../field/Field.tsx";
import { Slider } from "./Slider.tsx";
import { TextField } from "./Text.tsx";
import "../../foundation/input.css";
import "../styles/base.css";
import "../styles/field.css";
import "../styles/special.css";

export interface PinFieldProps extends ControlProps, Pick<RootProps, "className" | "style"> {
  length?: number;
  value?: string;
  defaultValue?: string;
  onChange?: ValueChange<string>;
  /** 填满时触发一次；改动后再填满会再触发 */
  onComplete?: (value: string) => void;
  /** 默认只收数字 */
  alphabet?: "digits" | "letters";
  secret?: boolean;
  /** 每几位隔开一点 */
  group?: number;
  autoFocus?: boolean;
  ref?: Ref<HTMLInputElement>;
}

/** 验证码。真正的输入框只有一个，所以粘贴、自动填充、输入法和读屏都照常工作，格子只是画出来的。 */
export function PinField(props: PinFieldProps) {
  const { length = 6, value, defaultValue = "", onChange: onValueChange, onComplete, alphabet = "digits", secret, group, autoFocus, className, ref, ...rest } = props;
  const control = useControl(rest);
  const [now, set] = useControlled(value, defaultValue, onValueChange);
  const [caret, setCaret] = useState<number | null>(null);
  return (
    <div style={props.style} className={cx("du-forms-pin", className)} data-size={control.size} data-tone={control.tone} aria-disabled={control.disabled || undefined}>
      <input
        {...control.native}
        ref={ref}
        autoFocus={autoFocus}
        autoComplete="one-time-code"
        inputMode={alphabet === "digits" ? "numeric" : "text"}
        autoCapitalize="characters"
        spellCheck={false}
        type="text"
        value={now}
        disabled={control.disabled}
        readOnly={control.readOnly}
        aria-required={control.required || undefined}
        onChange={(event) => {
          const clean = halfWidth(event.target.value).replace(alphabet === "digits" ? /\D/g : /[^0-9a-z]/gi, "").toUpperCase().slice(0, length);
          set(clean, { reason: "type" });
          setCaret(Math.min(clean.length, length - 1));
          if (clean.length === length && clean !== now) onComplete?.(clean);
        }}
        onFocus={() => setCaret(Math.min(now.length, length - 1))}
        onBlur={() => setCaret(null)}
        // 光标总在末尾：格子里没有“插在中间”这回事
        onSelect={(event) => event.currentTarget.setSelectionRange(now.length, now.length)}
      />
      {Array.from({ length }, (_, at) => (
        <span
          key={at}
          aria-hidden="true"
          className={cx("du-forms-pin-cell", caret === at && "is-here", at < now.length && "is-filled", group !== undefined && at > 0 && at % group === 0 && "is-apart")}
        >
          {at < now.length ? (secret ? "•" : now[at]) : null}
        </span>
      ))}
    </div>
  );
}

const named: Record<string, string> = {
  " ": "Space", ArrowUp: "↑", ArrowDown: "↓", ArrowLeft: "←", ArrowRight: "→", Escape: "Esc", Delete: "Del",
};

/** 从一次按键读出组合，修饰键次序固定，跨系统用 Mod 表示 ⌘ 或 Ctrl。 */
export function readShortcut(event: { key: string; code: string; ctrlKey: boolean; metaKey: boolean; altKey: boolean; shiftKey: boolean }): string | null {
  if (/^(Control|Shift|Alt|Meta|Process|Unidentified|Dead)$/.test(event.key) && !/^(Key|Digit)/.test(event.code)) return null;
  // 输入法开着或按住 Alt 时 key 不是字母，以物理键为准
  const physical = /^Key([A-Z])$/.exec(event.code)?.[1] ?? /^Digit(\d)$/.exec(event.code)?.[1];
  const key = physical ?? named[event.key] ?? (event.key.length === 1 ? event.key.toUpperCase() : event.key);
  const main = isMac ? event.metaKey : event.ctrlKey;
  const other = isMac ? event.ctrlKey : event.metaKey;
  const parts = [main && "Mod", other && (isMac ? "Ctrl" : "Win"), event.altKey && "Alt", event.shiftKey && "Shift"].filter(Boolean) as string[];
  // 单个字母会挡住打字，只有功能键可以单独用
  if (!parts.some((part) => part !== "Shift") && !/^F\d{1,2}$/.test(key)) return null;
  return [...parts, key].join("+");
}

export interface ShortcutFieldProps extends ControlProps, RootProps {
  /** 例如 "Mod+Shift+K"；空字符串表示没有设置 */
  value?: string;
  defaultValue?: string;
  onChange?: ValueChange<string>;
  /** 冲突检查：返回说明就不采用，继续等下一个组合 */
  check?: (combination: string) => string | null | undefined;
}

/** 录快捷键：点一下，按组合键。Esc 放弃，退格清空。 */
export function ShortcutField({ value, defaultValue = "", onChange: onValueChange, check, className, style, ref, ...rest }: ShortcutFieldProps) {
  const words = useWords();
  const control = useControl(rest);
  const [now, set] = useControlled(value, defaultValue, onValueChange);
  const [recording, setRecording] = useState(false);
  const [problem, setProblem] = useState<{ keys: string; text: string } | null>(null);
  const box = useRef<HTMLButtonElement>(null);
  const still = control.disabled || control.readOnly;

  const listen = useEvent((event: KeyboardEvent) => {
    if (event.key === "Tab" && !event.ctrlKey && !event.altKey && !event.metaKey) return setRecording(false);
    event.preventDefault();
    event.stopImmediatePropagation();
    if (event.repeat) return;
    const bare = !event.ctrlKey && !event.altKey && !event.metaKey;
    if (event.key === "Escape" && bare) return setRecording(false);
    if ((event.key === "Backspace" || event.key === "Delete") && bare) {
      set("", { reason: "clear" });
      return setRecording(false);
    }
    const keys = readShortcut(event);
    if (!keys) return;
    const taken = check?.(keys);
    if (taken) return setProblem({ keys, text: taken });
    set(keys, { reason: "type" });
    setRecording(false);
  });
  useEffect(() => {
    if (!recording) return setProblem(null);
    window.addEventListener("keydown", listen, true);
    return () => window.removeEventListener("keydown", listen, true);
  }, [recording, listen]);

  return (
    <div style={style} ref={ref} className={cx("du-forms-shortcut", className)}>
      <div className={cx("du-foundation-field du-forms-frame", recording && "is-active", control.disabled && "is-disabled")} data-size={control.size} data-tone={problem ? "danger" : control.tone}>
        <button
          {...control.native}
          ref={box}
          type="button"
          disabled={control.disabled}
          className="du-forms-input du-forms-shortcut-face"
          aria-pressed={recording}
          onClick={() => {
            if (!still) setRecording(!recording);
          }}
          onBlur={() => setRecording(false)}
        >
          {recording
            ? <span className="du-forms-hintish">{problem ? <Shortcut keys={problem.keys} /> : words.recording}</span>
            : now ? <Shortcut keys={now} /> : <span className="du-forms-hintish">{words.noShortcut}</span>}
        </button>
        {now && !still && !recording ? (
          <IconButton size="xs" icon="close" label={words.clear} onClick={() => set("", { reason: "clear" })} />
        ) : null}
        {!now && !still && !recording ? <span className="du-forms-slot"><Icon name="edit" size="sm" /></span> : null}
      </div>
      <span role="status" className="du-forms-shortcut-note">{problem?.text}</span>
    </div>
  );
}

interface Hsv {
  h: number;
  s: number;
  v: number;
}

function toHsv(hex: string): Hsv {
  const [r, g, b] = [1, 3, 5].map((at) => parseInt(hex.slice(at, at + 2), 16) / 255) as [number, number, number];
  const top = Math.max(r, g, b);
  const span = top - Math.min(r, g, b);
  const h = span === 0 ? 0 : top === r ? ((g - b) / span + 6) % 6 : top === g ? (b - r) / span + 2 : (r - g) / span + 4;
  return { h: h * 60, s: top === 0 ? 0 : span / top, v: top };
}

function toHex({ h, s, v }: Hsv): string {
  const part = (n: number) => {
    const k = (n + h / 60) % 6;
    return Math.round((v - v * s * Math.max(0, Math.min(k, 4 - k, 1))) * 255).toString(16).padStart(2, "0");
  };
  return `#${part(5)}${part(3)}${part(1)}`;
}

/** 认得 #abc、abc、#aabbcc 和 rgb(…)，认不出返回 null。 */
export function readColor(text: string): string | null {
  const plain = halfWidth(text).trim().toLowerCase();
  const short = /^#?([0-9a-f])([0-9a-f])([0-9a-f])$/.exec(plain);
  if (short) return `#${short.slice(1).map((digit) => digit + digit).join("")}`;
  const long = /^#?([0-9a-f]{6})$/.exec(plain);
  if (long) return `#${long[1]}`;
  const parts = /^rgba?\(\s*(\d{1,3})[\s,]+(\d{1,3})[\s,]+(\d{1,3})/.exec(plain);
  return parts ? `#${parts.slice(1, 4).map((part) => clamp(Number(part), 0, 255).toString(16).padStart(2, "0")).join("")}` : null;
}

export interface ColorFieldProps extends ControlProps, RootProps {
  /** #rrggbb；空字符串表示没有选 */
  value?: string;
  defaultValue?: string;
  onChange?: ValueChange<string>;
  onCommit?: (value: string) => void;
  /** 常用色，带名字才读得出来 */
  swatches?: readonly { value: string; label: string }[];
  /** 只能从常用色里选 */
  swatchesOnly?: boolean;
}

export function ColorField({ value, defaultValue = "", onChange: onValueChange, onCommit, swatches = [], swatchesOnly, className, style, ref, ...rest }: ColorFieldProps) {
  const words = useWords();
  const control = useControl(rest);
  const [now, set] = useControlled(value, defaultValue, onValueChange);
  const [open, setOpen] = useState(false);
  const [text, setText] = useState<string | null>(null);
  // 黑白灰读不出色相，拖动时自己记着，色相滑块才不会跳回红色
  const [mix, setMix] = useState<Hsv>(() => toHsv(readColor(now) ?? "#ae4f2c"));
  const anchor = useRef<HTMLButtonElement>(null);
  const plane = useRef<HTMLDivElement>(null);
  const known = readColor(now);
  const hsv = known && toHex(mix) !== known ? toHsv(known) : mix;

  const paint = (next: Hsv, reason: "drag" | "step") => {
    setMix(next);
    set(toHex(next), { reason });
  };
  const at = (x: number, y: number) => {
    const area = plane.current!.getBoundingClientRect();
    paint({ h: hsv.h, s: clamp((x - area.left) / area.width, 0, 1), v: 1 - clamp((y - area.top) / area.height, 0, 1) }, "drag");
  };
  const finish = () => {
    setOpen(false);
    setText(null);
    onCommit?.(now);
  };
  const label = swatches.find((swatch) => readColor(swatch.value) === known)?.label ?? now;

  return (
    <div style={style} ref={ref} className={cx("du-forms-color", className)}>
      <button
        {...control.native}
        ref={anchor}
        type="button"
        className="du-foundation-field du-forms-frame du-forms-color-face"
        data-size={control.size}
        data-tone={control.tone}
        disabled={control.disabled || control.readOnly}
        aria-haspopup="dialog"
        aria-expanded={open}
        onClick={() => (open ? finish() : setOpen(true))}
      >
        <i className={cx("du-forms-chip", !known && "is-none")} style={{ background: known ?? undefined }} />
        <span className={known ? undefined : "du-forms-hintish"}>{known ? label : words.choose}</span>
      </button>
      <Popup
        open={open}
        onClose={finish}
        anchor={anchor}
        role="dialog"
        label={words.choose}
        focus="first"
        width={swatchesOnly ? undefined : 248}
        maxHeight={460}
        className="du-forms-color-panel"
      >
        {swatches.length ? (
          <div className="du-forms-swatches" role="listbox" aria-label={words.choose}>
            {swatches.map((swatch) => {
              const picked = readColor(swatch.value) === known;
              return (
                <button
                  key={swatch.value}
                  type="button"
                  role="option"
                  aria-selected={picked}
                  aria-label={swatch.label}
                  title={swatch.label}
                  style={{ background: swatch.value }}
                  onClick={() => {
                    set(readColor(swatch.value) ?? swatch.value, { reason: "pick" });
                    if (swatchesOnly) {
                      setOpen(false);
                      onCommit?.(readColor(swatch.value) ?? swatch.value);
                    }
                  }}
                >
                  {picked ? <Icon name="check" size="sm" /> : null}
                </button>
              );
            })}
          </div>
        ) : null}
        {swatchesOnly ? null : (
          <>
            <div
              ref={plane}
              className="du-forms-plane"
              style={{ background: `linear-gradient(to top, #000, transparent), linear-gradient(to right, #fff, hsl(${hsv.h} 100% 50%))` }}
              role="slider"
              tabIndex={0}
              aria-label={words.saturation}
              aria-valuenow={Math.round(hsv.s * 100)}
              aria-valuetext={`${Math.round(hsv.s * 100)}% / ${Math.round(hsv.v * 100)}%`}
              onPointerDown={(event) => {
                if (event.button !== 0) return;
                event.currentTarget.setPointerCapture(event.pointerId);
                at(event.clientX, event.clientY);
              }}
              onPointerMove={(event) => {
                if (event.currentTarget.hasPointerCapture(event.pointerId)) at(event.clientX, event.clientY);
              }}
              onKeyDown={(event) => {
                const by = event.shiftKey ? 0.1 : 0.01;
                const move = { ArrowLeft: [-by, 0], ArrowRight: [by, 0], ArrowUp: [0, by], ArrowDown: [0, -by] }[event.key];
                if (!move) return;
                event.preventDefault();
                paint({ h: hsv.h, s: clamp(hsv.s + move[0]!, 0, 1), v: clamp(hsv.v + move[1]!, 0, 1) }, "step");
              }}
            >
              <i style={{ left: `${hsv.s * 100}%`, top: `${(1 - hsv.v) * 100}%`, background: known ?? undefined }} />
            </div>
            <Slider
              aria-label={words.hue}
              className="du-forms-hue"
              min={0}
              max={359}
              value={Math.round(hsv.h)}
              format={(degree) => `${degree}°`}
              onChange={(h, { reason }) => paint({ ...hsv, h }, reason === "drag" ? "drag" : "step")}
            />
            <TextField
              aria-label={words.hexColor}
              size="sm"
              value={text ?? now}
              invalid={text !== null && text !== "" && !readColor(text)}
              start={<i className="du-forms-chip" style={{ background: known ?? undefined }} />}
              onChange={(next) => {
                setText(next);
                const read = readColor(next);
                if (read || next === "") {
                  if (read) setMix(toHsv(read));
                  set(read ?? "", { reason: "type" });
                }
              }}
              onBlur={() => setText(null)}
            />
          </>
        )}
      </Popup>
    </div>
  );
}
