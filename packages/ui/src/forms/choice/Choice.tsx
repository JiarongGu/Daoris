import { useMergedRef } from "../../foundation/hooks.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Badge } from "../../foundation/Status.tsx";
import { renderIcon } from "../../foundation/Icon.tsx";
import type { IconSource } from "../../foundation/Icon.tsx";
import { Segments } from "../../foundation/Segments.tsx";
import type { SegmentOption } from "../../foundation/Segments.tsx";
import { CheckInput, SwitchMark } from "../../foundation/Check.tsx";
import { useId, useRef, useState } from "react";
import type { ReactNode, Ref } from "react";
import { clamp, cx, useControlled, useEvent } from "../core/base.ts";
import type { ChangeMeta, ValueChange } from "../core/base.ts";
import { useWords } from "../core/words.tsx";
import { FieldInside, useControl } from "../field/Field.tsx";
import type { ControlProps } from "../field/Field.tsx";
import "../styles/base.css";
import "../styles/choice.css";
import "../../foundation/chip.css";

export interface CheckboxProps extends ControlProps, Pick<RootProps, "className" | "style"> {
  checked?: boolean;
  defaultChecked?: boolean;
  /** shift 是按住 Shift 点的，列表据此连选一段 */
  onChange?: (checked: boolean, how: { shift: boolean }) => void;
  /** 只选中了下级的一部分 */
  mixed?: boolean;
  /** 现在不能勾的原因，写在说明的位置 */
  disabledReason?: ReactNode;
  label?: ReactNode;
  description?: ReactNode;
  name?: string;
  value?: string;
  ref?: Ref<HTMLInputElement>;
}

export function Checkbox(props: CheckboxProps) {
  const { checked, defaultChecked = false, onChange, mixed = false, label, disabledReason, description: about_, name, value, className, ref, ...rest } = props, description = disabledReason ?? about_;
  const about = useId(), shift = useRef(false);
  const control = useControl({
    ...rest, disabled: disabledReason ? true : rest.disabled, "aria-describedby": [rest["aria-describedby"], description ? about : ""].filter(Boolean).join(" ") || undefined,
  });
  const [now, set] = useControlled<boolean, [{ shift: boolean }]>(checked, defaultChecked, onChange);
  return (
    <label style={props.style} className={cx("du-forms-option-line", control.disabled && "is-disabled", className)} data-size={control.size} data-tone={control.tone}>
      <CheckInput
        {...control.native}
        ref={ref}
        mixed={mixed && !now}
        name={name}
        value={value}
        checked={now}
        disabled={control.disabled}
        aria-readonly={control.readOnly || undefined}
        aria-required={control.required || undefined}
        onClick={(event) => { shift.current = event.shiftKey; }}
        onChange={(on) => {
          if (!control.readOnly) set(on, { shift: shift.current });
          shift.current = false;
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

export interface SwitchProps extends ControlProps, RootProps<HTMLLabelElement> {
  checked?: boolean;
  defaultChecked?: boolean;
  /** 返回 Promise 时开关先拨过去并显示进行中；失败自己拨回来 */
  onChange?: (checked: boolean) => void | Promise<unknown>;
  label?: ReactNode;
  description?: ReactNode;
  icon?: IconSource;
  /** 现在不能拨的原因，写在说明的位置 */
  disabledReason?: ReactNode;
  /** 开关放在文字右边（设置页的一行） */
  side?: boolean;
}

/** 拨一下就生效的开关。要一起提交的用 Checkbox。 */
export function Switch(props: SwitchProps) {
  const { checked, defaultChecked = false, onChange: onCheckedChange, label, icon, disabledReason, description: about_, side, className, ...rest } = props, description = disabledReason ?? about_;
  const about = useId();
  const control = useControl({
    ...rest, disabled: disabledReason ? true : rest.disabled, "aria-describedby": [rest["aria-describedby"], description ? about : ""].filter(Boolean).join(" ") || undefined,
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
    <label style={props.style} ref={props.ref}
      className={cx("du-forms-option-line is-switch", side && "is-trailing", control.disabled && "is-disabled", className)}
      data-size={control.size}
    >
      <SwitchMark checked={now} busy={ahead !== null}>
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
      </SwitchMark>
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
  icon?: IconSource;
  /** 卡片右上角的一小句，例如“推荐” */
  note?: ReactNode;
  disabled?: boolean;
  /** 现在不能选的原因，写在说明的位置 */
  disabledReason?: ReactNode;
}

interface GroupLook {
  /** lines 一行一个；inline 并排；cards 带边框的卡片 */
  layout?: "lines" | "inline" | "cards";
  /** 卡片一行几张 */
  columns?: number;
  className?: string;
}

export interface CheckboxGroupProps<V extends string> extends ControlProps, GroupLook, Pick<RootProps, "style" | "ref"> {
  options: readonly Choice<V>[];
  value?: readonly V[];
  defaultValue?: readonly V[];
  onChange?: ValueChange<V[]>;
  /** 最前面加一个全选；半选时显示横线 */
  selectAll?: boolean | string;
  max?: number;
}

export function CheckboxGroup<V extends string>(props: CheckboxGroupProps<V>) {
  const { options, value, defaultValue, onChange: onValueChange, selectAll, max = Infinity, layout = "lines", columns, className, ...rest } = props;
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
    <div style={props.style} ref={props.ref} {...control.region} role="group" data-layout={layout} data-tone={control.tone} className={cx("du-forms-choices", className)}>
      <FieldInside>
        {selectAll ? (
          <Checkbox
            size={control.size}
            disabled={control.disabled}
            readOnly={control.readOnly}
            className="is-all"
            label={typeof selectAll === "string" ? selectAll : words.selectAll}
            checked={live.length > 0 && count === live.length}
            mixed={count > 0 && count < live.length}
            onChange={() => {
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
                onChange={(next) => toggle(option.value, next)}
                className={layout === "cards" ? "du-forms-card" : undefined}
                label={<ChoiceWords option={option} />}
                disabledReason={option.disabledReason}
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
      {option.icon ? <span className="du-forms-slot">{renderIcon(option.icon)}</span> : null}
      {option.label}
      {option.note ? <Badge size="sm" tone="accent">{option.note}</Badge> : null}
    </span>
  );
}

export interface RadioGroupProps<V extends string> extends ControlProps, GroupLook, Pick<RootProps, "style" | "ref"> {
  options: readonly Choice<V>[];
  value?: V | null;
  defaultValue?: V | null;
  onChange?: ValueChange<V>;
  name?: string;
}

/** 单选。方向键在可选的几项之间走并选中，与系统习惯一致。 */
export function RadioGroup<V extends string>(props: RadioGroupProps<V>) {
  const { options, value, defaultValue = null, onChange: onValueChange, name, layout = "lines", columns, className, ...rest } = props;
  const own = useId();
  const control = useControl(rest);
  const [now, set] = useControlled<V | null, [ChangeMeta]>(
    value, defaultValue, onValueChange as ((next: V | null, meta: ChangeMeta) => void) | undefined,
  );
  return (
    <div style={props.style} ref={props.ref}
      {...control.region}
      role="radiogroup"
      aria-required={control.required || undefined}
      aria-readonly={control.readOnly || undefined}
      data-layout={layout}
      data-tone={control.tone}
      className={cx("du-forms-choices", className)}
    >
      <div className="du-forms-choices-body" style={columns ? { gridTemplateColumns: `repeat(${columns}, minmax(0, 1fr))` } : undefined}>
        {options.map((option) => {
          const off = control.disabled || option.disabled || !!option.disabledReason, words = option.disabledReason ?? option.description;
          return (
            <label
              key={option.value}
              className={cx("du-forms-option-line", layout === "cards" && "du-forms-card", off && "is-disabled")}
              data-size={control.size}
            >
              <input
                type="radio"
                className="du-foundation-check"
                name={name ?? own}
                value={option.value}
                checked={now === option.value}
                disabled={off}
                aria-describedby={words ? `${own}-${option.value}` : undefined}
                onChange={() => {
                  if (!control.readOnly) set(option.value, { reason: "pick" });
                }}
              />
              <span className="du-forms-option-words">
                <ChoiceWords option={option} />
                {words ? <span id={`${own}-${option.value}`} className="du-forms-about">{words}</span> : null}
              </span>
            </label>
          );
        })}
      </div>
    </div>
  );
}

export interface SegmentedProps<V extends string> extends ControlProps, RootProps {
  options: readonly SegmentOption<V>[];
  value?: V;
  defaultValue?: V;
  onChange?: ValueChange<V>;
  /** 撑满一行，每段一样宽 */
  block?: boolean;
  /** 只显示图标，名字留给读屏和悬停提示 */
  iconOnly?: boolean;
}

/** 三五个互斥的选择并排放，用在表单里。别处直接用 Segments。 */
export function Segmented<V extends string>({ options, value, defaultValue, onChange, block, iconOnly, className, style, ref, ...rest }: SegmentedProps<V>) {
  const control = useControl(rest);
  const [now, set] = useControlled<V, [ChangeMeta]>(value, defaultValue ?? (options[0]?.value as V), onChange);
  return <Segments style={style} ref={ref} {...control.region} value={now} options={options} size={control.size} block={block} iconOnly={iconOnly} disabled={control.disabled} className={className}
    onChange={(next) => { if (!control.readOnly) set(next, { reason: "pick" }); }} />;
}

export interface ChipsProps<V extends string> extends ControlProps, RootProps {
  options: readonly Choice<V>[];
  value?: readonly V[];
  defaultValue?: readonly V[];
  onChange?: ValueChange<V[]>;
  /** 只能选一个；再点一次取消 */
  single?: boolean;
  max?: number;
}

/** 一排可以点亮的小块，用来筛选和打标签。整排只占一个 Tab 位，方向键在里面走。 */
export function Chips<V extends string>(props: ChipsProps<V>) {
  const { options, value, defaultValue, onChange: onValueChange, single, max = Infinity, className, ...rest } = props;
  const control = useControl(rest);
  const [now, set] = useControlled<readonly V[], [ChangeMeta]>(
    value, defaultValue ?? [], onValueChange as ((next: readonly V[], meta: ChangeMeta) => void) | undefined,
  );
  const [here, setHere] = useState(0);
  const box = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(box, props.ref);
  const stop = clamp(here, 0, options.length - 1);
  return (
    <div style={props.style}
      {...control.region}
      ref={outer}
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
            className={cx("du-foundation-chip", on && "is-on")}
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
            {renderIcon(option.icon, "sm")}
            {option.label}
          </button>
        );
      })}
    </div>
  );
}
