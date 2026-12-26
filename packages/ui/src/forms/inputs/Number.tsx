import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useRef, useState } from "react";
import type { ReactNode, Ref } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { clamp, composing, cx, halfWidth, useControlled, useEvent, useHold, useMergedRef } from "../core/base.ts";
import type { ChangeMeta, ValueChange } from "../core/base.ts";
import { useFormsSettings } from "../core/words.tsx";
import { useControl } from "../field/Field.tsx";
import type { ControlProps } from "../field/Field.tsx";
import { Frame } from "./Frame.tsx";
import "../styles/base.css";
import "../styles/field.css";

/** 加减乘除与括号。写错返回 null。 */
export function calculate(text: string): number | null {
  const source = halfWidth(text).replace(/[,\s，_]/g, "").replace(/×/g, "*").replace(/÷/g, "/");
  let at = 0;
  const atom = (): number => {
    if (source[at] === "(") {
      at += 1;
      const inner = sum();
      if (source[at] !== ")") return NaN;
      at += 1;
      return inner;
    }
    if (source[at] === "-" || source[at] === "+") {
      const sign = source[at] === "-" ? -1 : 1;
      at += 1;
      return sign * atom();
    }
    const found = /^\d*\.?\d+(?:e[+-]?\d+)?|^\d+\.?/i.exec(source.slice(at));
    if (!found) return NaN;
    at += found[0].length;
    return Number(found[0]);
  };
  const product = (): number => {
    let left = atom();
    while (source[at] === "*" || source[at] === "/") {
      const times = source[at] === "*";
      at += 1;
      const right = atom();
      left = times ? left * right : left / right;
    }
    return left;
  };
  const sum = (): number => {
    let left = product();
    while (source[at] === "+" || source[at] === "-") {
      const plus = source[at] === "+";
      at += 1;
      const right = product();
      left = plus ? left + right : left - right;
    }
    return left;
  };
  if (!source) return null;
  const total = sum();
  return at === source.length && Number.isFinite(total) ? total : null;
}

function decimals(value: number): number {
  const text = String(value);
  const exponent = /e-(\d+)$/.exec(text);
  return exponent ? Number(exponent[1]) : (text.split(".")[1]?.length ?? 0);
}

export interface NumberFieldProps extends ControlProps, Pick<RootProps, "className" | "style"> {
  value?: number | null;
  defaultValue?: number | null;
  onChange?: ValueChange<number | null>;
  onCommit?: (value: number | null) => void;
  min?: number;
  max?: number;
  step?: number;
  /** 保留几位小数；默认与 step 一致 */
  precision?: number;
  prefix?: ReactNode;
  suffix?: ReactNode;
  start?: ReactNode;
  /** 不在编辑时怎么显示；默认按语言加千分位 */
  format?: (value: number) => string;
  placeholder?: string;
  /** 加减按钮：右侧上下叠放、两侧分开，或不要 */
  steppers?: "stacked" | "split" | "none";
  ref?: Ref<HTMLInputElement>;
}

/**
 * 数字框。上下键按步长走，Shift 十倍，Alt 十分之一；可以直接写算式；全角数字自动转半角。
 * 打字时不纠正，离开或回车时才收进范围。
 */
export function NumberField(props: NumberFieldProps) {
  const {
    value, defaultValue = null, onChange: onValueChange, onCommit, min = -Infinity, max = Infinity, step = 1, precision,
    prefix, suffix, start, format, placeholder, steppers = "stacked", className, ref, ...rest
  } = props;
  const { locale, words } = useFormsSettings();
  const control = useControl(rest);
  const [now, set] = useControlled<number | null, [ChangeMeta]>(value, defaultValue, onValueChange);
  const [draft, setDraft] = useState<string | null>(null);
  const box = useRef<HTMLInputElement>(null);
  const merged = useMergedRef(box, ref);
  const begun = useRef<number | null>(now);
  const latest = useRef(now);
  latest.current = now;

  const places = precision ?? decimals(step);
  const tidy = (raw: number) => {
    const inside = clamp(raw, min, max);
    const shift = 10 ** places;
    return clamp(Math.round((inside + Number.EPSILON * Math.sign(inside)) * shift) / shift, min, max);
  };
  const show = (raw: number) => format?.(raw) ?? new Intl.NumberFormat(locale, { maximumFractionDigits: Math.max(places, 0) }).format(raw);
  const plain = (raw: number | null) => (raw === null ? "" : String(raw));

  const settle = useEvent(() => {
    if (draft !== null) {
      const read = draft.trim() === "" ? null : calculate(draft);
      // 看不懂的内容不猜，退回上一个有效的数
      const next = draft.trim() === "" ? null : read === null ? latest.current : tidy(read);
      setDraft(null);
      set(next, { reason: "commit" });
      latest.current = next;
    }
    if (!Object.is(begun.current, latest.current)) {
      begun.current = latest.current;
      onCommit?.(latest.current);
    }
  });

  const walk = useEvent((direction: 1 | -1, times?: number) => {
    if (control.disabled || control.readOnly) return;
    const written = draft === null ? null : calculate(draft);
    const from = written ?? latest.current;
    const by = step * (times ?? 1);
    // 空着时第一下给出起点，而不是跳过它
    const raw = from === null ? (Number.isFinite(min) ? min : Number.isFinite(max) && max < 0 ? max : 0) : from + direction * by;
    const shift = 10 ** Math.max(places, decimals(by));
    const next = precision === undefined ? clamp(Math.round(raw * shift) / shift, min, max) : tidy(raw);
    latest.current = next;
    set(next, { reason: "step" });
    setDraft(document.activeElement === box.current ? plain(next) : null);
  });

  const up = useHold(() => walk(1));
  const down = useHold(() => walk(-1));
  const release = useEvent(() => {
    up.stop();
    down.stop();
    if (document.activeElement !== box.current) settle();
  });
  useEffect(() => {
    window.addEventListener("blur", release);
    return () => window.removeEventListener("blur", release);
  }, [release]);

  const idle = !control.disabled && !control.readOnly;
  const stepper = (direction: "up" | "down") => {
    const hold = direction === "up" ? up : down;
    const stuck = !idle || (now !== null && (direction === "up" ? now >= max : now <= min));
    return (
      <button
        type="button"
        tabIndex={-1}
        aria-label={direction === "up" ? words.increase : words.decrease}
        aria-controls={control.id}
        disabled={stuck}
        onPointerDown={(event) => {
          if (event.button !== 0) return;
          event.preventDefault();
          event.currentTarget.setPointerCapture(event.pointerId);
          hold.start();
        }}
        onPointerUp={release}
        onPointerCancel={release}
        onLostPointerCapture={release}
        // 读屏软件只发 click，不发按压
        onClick={(event) => {
          if (event.detail === 0) walk(direction === "up" ? 1 : -1);
        }}
      >
        {direction === "up" ? <Icon name="plus" size={steppers === "split" ? "sm" : "xs"} /> : <Icon name="minus" size={steppers === "split" ? "sm" : "xs"} />}
      </button>
    );
  };

  return (
    <Frame style={props.style}
      control={control}
      prefix={prefix}
      start={start}
      className={cx("du-forms-number", steppers === "split" && "is-split", className)}
    >
      {steppers === "split" ? <span className="du-forms-step is-start">{stepper("down")}</span> : null}
      <input
        {...control.native}
        ref={merged}
        className="du-forms-input"
        role="spinbutton"
        inputMode="decimal"
        autoComplete="off"
        spellCheck={false}
        placeholder={placeholder}
        disabled={control.disabled}
        readOnly={control.readOnly}
        aria-required={control.required || undefined}
        aria-valuenow={now ?? undefined}
        aria-valuemin={Number.isFinite(min) ? min : undefined}
        aria-valuemax={Number.isFinite(max) ? max : undefined}
        aria-valuetext={now === null ? undefined : show(now)}
        value={draft ?? (now === null ? "" : show(now))}
        onFocus={() => {
          begun.current = now;
          if (!control.readOnly) setDraft(plain(now));
          requestAnimationFrame(() => {
            if (document.activeElement === box.current) box.current?.select();
          });
        }}
        onChange={(event) => {
          const text = event.target.value;
          setDraft(text);
          // 写到一半就是范围内的数，先让外面看见；其余等离开时再定
          const read = text.trim() === "" ? null : calculate(text);
          if (text.trim() === "" || (read !== null && read >= min && read <= max && decimals(read) <= Math.max(places, 0))) {
            latest.current = read;
            set(read, { reason: "type" });
          }
        }}
        onBlur={settle}
        onKeyDown={(event) => {
          if (composing(event)) return;
          if (event.key === "ArrowUp" || event.key === "ArrowDown") {
            event.preventDefault();
            walk(event.key === "ArrowUp" ? 1 : -1, event.shiftKey ? 10 : event.altKey ? 0.1 : 1);
          } else if (event.key === "PageUp" || event.key === "PageDown") {
            event.preventDefault();
            walk(event.key === "PageUp" ? 1 : -1, 10);
          } else if (event.key === "Enter") {
            settle();
            setDraft(plain(latest.current));
          } else if (event.key === "Escape" && draft !== null && draft !== plain(begun.current)) {
            event.preventDefault();
            event.stopPropagation();
            latest.current = begun.current;
            set(begun.current, { reason: "commit" });
            setDraft(plain(begun.current));
          }
        }}
      />
      {suffix ? <span className="du-forms-unit">{suffix}</span> : null}
      {steppers === "none" ? null : (
        <span className={cx("du-forms-step", steppers === "split" ? "is-end" : "is-stacked")}>
          {stepper("up")}
          {steppers === "stacked" ? stepper("down") : null}
        </span>
      )}
    </Frame>
  );
}
