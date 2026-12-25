import { useId, useLayoutEffect, useRef, useState } from "react";
import type { ReactNode, Ref } from "react";
import { Spinner } from "../../foundation/spinner.tsx";
import { clamp, cx, useControlled, useEvent, useMergedRef } from "../core/base.ts";
import type { ChangeMeta, ValueChange } from "../core/base.ts";
import { useWords } from "../core/words.tsx";
import { FieldInside, useControl } from "../field/Field.tsx";
import type { ControlProps } from "../field/Field.tsx";
import "../styles/base.css";
import "../styles/choice.css";

export interface CheckboxProps extends ControlProps {
  checked?: boolean;
  defaultChecked?: boolean;
  onCheckedChange?: (checked: boolean) => void;
  /** 只选中了下级的一部分 */
  indeterminate?: boolean;
  label?: ReactNode;
  description?: ReactNode;
  name?: string;
  value?: string;
  className?: string;
  ref?: Ref<HTMLInputElement>;
}

export function Checkbox(props: CheckboxProps) {
  const { checked, defaultChecked = false, onCheckedChange, indeterminate = false, label, description, name, value, className, ref, ...rest } = props;
  const about = useId();
  const control = useControl({
    ...rest, "aria-describedby": [rest["aria-describedby"], description ? about : ""].filter(Boolean).join(" ") || undefined,
  });
  const [now, set] = useControlled(checked, defaultChecked, onCheckedChange);
  const box = useRef<HTMLInputElement>(null);
  const merged = useMergedRef(box, ref);
  useLayoutEffect(() => {
    if (box.current) box.current.indeterminate = indeterminate;
  }, [indeterminate]);
  return (
    <label className={cx("du-forms-option-line", control.disabled && "is-disabled", className)} data-size={control.size} data-tone={control.tone}>
      <input
        {...control.native}
        ref={merged}
        type="checkbox"
        name={name}
        value={value}
        className="du-forms-box"
        checked={now}
        disabled={control.disabled}
        aria-readonly={control.readOnly || undefined}
        aria-required={control.required || undefined}
        onChange={(event) => {
          if (!control.readOnly) set(event.target.checked);
        }}
      />
      {label || description ? (
        <span className="du-forms-option-words">
          {label ? <span>{label}</span> : null}
          {description ? <span id={about} className="du-forms-about">{description}</span> : null}
        </span>
      ) : null}
    </label>
  );
}

export interface SwitchProps extends ControlProps {
  checked?: boolean;
  defaultChecked?: boolean;
  /** 返回 Promise 时开关先拨过去并显示进行中；失败自己拨回来 */
  onCheckedChange?: (checked: boolean) => void | Promise<unknown>;
  label?: ReactNode;
  description?: ReactNode;
  /** 开关放在文字右边（设置页的一行） */
  trailing?: boolean;
  className?: string;
}

export function Switch(props: SwitchProps) {
  const { checked, defaultChecked = false, onCheckedChange, label, description, trailing, className, ...rest } = props;
  const about = useId();
  const control = useControl({
    ...rest, "aria-describedby": [rest["aria-describedby"], description ? about : ""].filter(Boolean).join(" ") || undefined,
  });
  const [own, setOwn] = useState(defaultChecked);
  const [ahead, setAhead] = useState<boolean | null>(null);
  const now = ahead ?? checked ?? own;
  const flip = useEvent(async (next: boolean) => {
    if (ahead !== null || control.readOnly) return;
    const answer = onCheckedChange?.(next);
    if (!(answer instanceof Promise)) return setOwn(next);
    setAhead(next);
    try {
      await answer;
      setOwn(next);
    } catch {
      // 由调用的一方说明原因，这里只负责回到真实的状态
    } finally {
      setAhead(null);
    }
  });
  return (
    <label
      className={cx("du-forms-option-line is-switch", trailing && "is-trailing", control.disabled && "is-disabled", className)}
      data-size={control.size}
    >
      <span className={cx("du-forms-switch", now && "is-on", ahead !== null && "is-busy")}>
        <input
          {...control.native}
          type="checkbox"
          role="switch"
          checked={now}
          disabled={control.disabled}
          aria-readonly={control.readOnly || undefined}
          aria-busy={ahead !== null || undefined}
          onChange={(event) => void flip(event.target.checked)}
        />
        <i>{ahead === null ? null : <Spinner size="xs" />}</i>
      </span>
      {label || description ? (
        <span className="du-forms-option-words">
          {label ? <span>{label}</span> : null}
          {description ? <span id={about} className="du-forms-about">{description}</span> : null}
        </span>
      ) : null}
    </label>
  );
}

export interface Choice<V extends string = string> {
  value: V;
  label: ReactNode;
  description?: ReactNode;
  icon?: ReactNode;
  /** 卡片右上角的一小句，例如“推荐” */
  note?: ReactNode;
  disabled?: boolean;
}

interface GroupLook {
  /** lines 一行一个；inline 并排；cards 带边框的卡片 */
  look?: "lines" | "inline" | "cards";
  /** 卡片一行几张 */
  columns?: number;
  className?: string;
}

export interface CheckboxGroupProps<V extends string> extends ControlProps, GroupLook {
  options: readonly Choice<V>[];
  value?: readonly V[];
  defaultValue?: readonly V[];
  onValueChange?: ValueChange<V[]>;
  /** 最前面加一个全选；半选时显示横线 */
  selectAll?: boolean | string;
  max?: number;
}

export function CheckboxGroup<V extends string>(props: CheckboxGroupProps<V>) {
  const { options, value, defaultValue, onValueChange, selectAll, max = Infinity, look = "lines", columns, className, ...rest } = props;
  const words = useWords();
  const control = useControl(rest);
  const [now, set] = useControlled<readonly V[], [ChangeMeta]>(
    value, defaultValue ?? [], onValueChange as ((next: readonly V[], meta: ChangeMeta) => void) | undefined,
  );
  const live = options.filter((option) => !option.disabled);
  const count = live.filter((option) => now.includes(option.value)).length;
  // 次序跟着选项走，而不是跟着点击的先后
  const order = (picked: Set<V>) => [
    ...options.filter((option) => picked.has(option.value)).map((option) => option.value),
    ...now.filter((one) => picked.has(one) && !options.some((option) => option.value === one)),
  ];
  const toggle = (one: V, on: boolean) => {
    const picked = new Set(now);
    if (on) picked.add(one);
    else picked.delete(one);
    set(order(picked), { reason: "pick" });
  };
  return (
    <div {...control.region} role="group" data-look={look} data-tone={control.tone} className={cx("du-forms-choices", className)}>
      <FieldInside>
        {selectAll ? (
          <Checkbox
            size={control.size}
            disabled={control.disabled}
            readOnly={control.readOnly}
            className="is-all"
            label={typeof selectAll === "string" ? selectAll : words.selectAll}
            checked={live.length > 0 && count === live.length}
            indeterminate={count > 0 && count < live.length}
            onCheckedChange={() => {
              const picked = new Set(now);
              const all = count === live.length;
              for (const option of live) {
                if (all) picked.delete(option.value);
                else if (picked.size < max) picked.add(option.value);
              }
              set(order(picked), { reason: all ? "clear" : "pick" });
            }}
          />
        ) : null}
        <div className="du-forms-choices-body" style={columns ? { gridTemplateColumns: `repeat(${columns}, minmax(0, 1fr))` } : undefined}>
          {options.map((option) => {
            const on = now.includes(option.value);
            const full = !on && now.length >= max;
            return (
              <Checkbox
                key={option.value}
                size={control.size}
                readOnly={control.readOnly}
                disabled={control.disabled || option.disabled || full}
                checked={on}
                onCheckedChange={(next) => toggle(option.value, next)}
                className={look === "cards" ? "du-forms-card" : undefined}
                label={<ChoiceWords option={option} />}
                description={option.description}
              />
            );
          })}
        </div>
      </FieldInside>
    </div>
  );
}

function ChoiceWords({ option }: { option: Choice }) {
  return (
    <span className="du-forms-choice-title">
      {option.icon ? <span className="du-forms-slot">{option.icon}</span> : null}
      {option.label}
      {option.note ? <em className="du-forms-tag">{option.note}</em> : null}
    </span>
  );
}

export interface RadioGroupProps<V extends string> extends ControlProps, GroupLook {
  options: readonly Choice<V>[];
  value?: V | null;
  defaultValue?: V | null;
  onValueChange?: ValueChange<V>;
  name?: string;
}

/** 单选。方向键在可选的几项之间走并选中，与系统习惯一致。 */
export function RadioGroup<V extends string>(props: RadioGroupProps<V>) {
  const { options, value, defaultValue = null, onValueChange, name, look = "lines", columns, className, ...rest } = props;
  const own = useId();
  const control = useControl(rest);
  const [now, set] = useControlled<V | null, [ChangeMeta]>(
    value, defaultValue, onValueChange as ((next: V | null, meta: ChangeMeta) => void) | undefined,
  );
  return (
    <div
      {...control.region}
      role="radiogroup"
      aria-required={control.required || undefined}
      aria-readonly={control.readOnly || undefined}
      data-look={look}
      data-tone={control.tone}
      className={cx("du-forms-choices", className)}
    >
      <div className="du-forms-choices-body" style={columns ? { gridTemplateColumns: `repeat(${columns}, minmax(0, 1fr))` } : undefined}>
        {options.map((option) => {
          const off = control.disabled || option.disabled;
          return (
            <label
              key={option.value}
              className={cx("du-forms-option-line", look === "cards" && "du-forms-card", off && "is-disabled")}
              data-size={control.size}
            >
              <input
                type="radio"
                className="du-forms-box is-round"
                name={name ?? own}
                value={option.value}
                checked={now === option.value}
                disabled={off}
                aria-describedby={option.description ? `${own}-${option.value}` : undefined}
                onChange={() => {
                  if (!control.readOnly) set(option.value, { reason: "pick" });
                }}
              />
              <span className="du-forms-option-words">
                <ChoiceWords option={option} />
                {option.description ? <span id={`${own}-${option.value}`} className="du-forms-about">{option.description}</span> : null}
              </span>
            </label>
          );
        })}
      </div>
    </div>
  );
}

export interface SegmentedProps<V extends string> extends ControlProps {
  options: readonly Choice<V>[];
  value?: V;
  defaultValue?: V;
  onValueChange?: ValueChange<V>;
  /** 撑满一行，每段一样宽 */
  fill?: boolean;
  /** 只显示图标，名字留给读屏和悬停提示 */
  iconsOnly?: boolean;
  className?: string;
}

/** 三五个互斥的选择并排放。选中的底块会滑过去。 */
export function Segmented<V extends string>(props: SegmentedProps<V>) {
  const { options, value, defaultValue, onValueChange, fill, iconsOnly, className, ...rest } = props;
  const own = useId();
  const control = useControl(rest);
  const [now, set] = useControlled<V, [ChangeMeta]>(value, defaultValue ?? (options[0]?.value as V), onValueChange);
  const box = useRef<HTMLDivElement>(null);
  const [spot, setSpot] = useState<{ left: number; width: number } | null>(null);
  const settle = useEvent(() => {
    const node = box.current?.querySelector<HTMLElement>(".du-forms-segment.is-on");
    const next = node ? { left: node.offsetLeft, width: node.offsetWidth } : null;
    setSpot((last) => (last?.left === next?.left && last?.width === next?.width ? last : next));
  });
  useLayoutEffect(settle, [now, options, fill, iconsOnly, control.size, settle]);
  useLayoutEffect(() => {
    if (!box.current) return;
    const watch = new ResizeObserver(settle);
    watch.observe(box.current);
    return () => watch.disconnect();
  }, [settle]);
  return (
    <div
      {...control.region}
      ref={box}
      role="radiogroup"
      data-size={control.size}
      className={cx("du-forms-segments", fill && "is-fill", control.disabled && "is-disabled", className)}
    >
      {spot ? <i className="du-forms-segment-thumb" style={{ width: spot.width, transform: `translateX(${spot.left}px)` }} /> : null}
      {options.map((option) => (
        <label
          key={option.value}
          className={cx("du-forms-segment", now === option.value && "is-on", option.disabled && "is-disabled")}
          title={iconsOnly && typeof option.label === "string" ? option.label : undefined}
        >
          <input
            type="radio"
            name={own}
            value={option.value}
            checked={now === option.value}
            disabled={control.disabled || option.disabled}
            onChange={() => {
              if (!control.readOnly) set(option.value, { reason: "pick" });
            }}
          />
          {option.icon}
          <span className={iconsOnly ? "du-foundation-hidden" : undefined}>{option.label}</span>
        </label>
      ))}
    </div>
  );
}

export interface ChipsProps<V extends string> extends ControlProps {
  options: readonly Choice<V>[];
  value?: readonly V[];
  defaultValue?: readonly V[];
  onValueChange?: ValueChange<V[]>;
  /** 只能选一个；再点一次取消 */
  single?: boolean;
  max?: number;
  className?: string;
}

/** 一排可以点亮的小块，用来筛选和打标签。整排只占一个 Tab 位，方向键在里面走。 */
export function Chips<V extends string>(props: ChipsProps<V>) {
  const { options, value, defaultValue, onValueChange, single, max = Infinity, className, ...rest } = props;
  const control = useControl(rest);
  const [now, set] = useControlled<readonly V[], [ChangeMeta]>(
    value, defaultValue ?? [], onValueChange as ((next: readonly V[], meta: ChangeMeta) => void) | undefined,
  );
  const [here, setHere] = useState(0);
  const box = useRef<HTMLDivElement>(null);
  const stop = clamp(here, 0, options.length - 1);
  return (
    <div
      {...control.region}
      ref={box}
      role="group"
      data-size={control.size}
      className={cx("du-forms-chips", className)}
      onKeyDown={(event) => {
        const way = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 }[event.key];
        const to = way ? (stop + way + options.length) % options.length : event.key === "Home" ? 0 : event.key === "End" ? options.length - 1 : -1;
        if (to < 0) return;
        event.preventDefault();
        setHere(to);
        box.current?.querySelectorAll<HTMLElement>("button")[to]?.focus();
      }}
    >
      {options.map((option, at) => {
        const on = now.includes(option.value);
        const off = control.disabled || option.disabled || (!on && !single && now.length >= max);
        return (
          <button
            key={option.value}
            type="button"
            className={cx("du-forms-chip-choice", on && "is-on")}
            aria-pressed={on}
            aria-disabled={off || undefined}
            tabIndex={at === stop && !control.disabled ? 0 : -1}
            onFocus={() => setHere(at)}
            onClick={() => {
              if (off || control.readOnly) return;
              const next = on ? now.filter((one) => one !== option.value) : single ? [option.value] : [...now, option.value];
              set(next, { reason: on ? "remove" : "pick" });
            }}
          >
            {option.icon}
            {option.label}
          </button>
        );
      })}
    </div>
  );
}
