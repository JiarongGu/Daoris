/* 用平常说话的方式写时间，边写边告诉你读成了什么。 */
import { useId, useRef, useState } from "react";
import type { Clock } from "./core/dates.ts";
import { describeMoment, readMoment, suggestMoments, type Moment } from "./core/moments.ts";
import { toWall } from "./core/zones.ts";
import { isComposing, useControlled } from "./parts/hooks.ts";
import { Popover } from "./parts/Popover.tsx";
import { useCalendarSettings } from "./parts/settings.tsx";
import { Shell, useShellIds, type FieldProps } from "./parts/Shell.tsx";
import "./styles/base.css";

export type MomentInputProps = FieldProps & {
  value?: Moment | null;
  defaultValue?: Moment | null;
  /** 选中或确认之后才给，写的过程中不给 */
  onChange?: (moment: Moment | null) => void;
  /** 只要日期，不列时刻 */
  dateOnly?: boolean;
  clock?: Clock;
  placeholder?: string;
};

export function MomentInput(props: MomentInputProps) {
  const settings = useCalendarSettings();
  const { dateOnly, clock = settings.clock, placeholder = dateOnly ? "例如 下周三、月底" : "例如 明天下午三点", disabled, readOnly, label = "时间" } = props;
  const ids = useShellIds();
  const id = useId();
  const box = useRef<HTMLDivElement>(null);
  const [value, setValue] = useControlled<Moment | null>(props.value, props.defaultValue ?? null, props.onChange);
  const [text, setText] = useState<string | null>(null);
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(0);
  const now = toWall(settings.now(), settings.timeZone);
  const shown = text ?? (value ? describeMoment(value, now, clock) : "");
  const options = open ? suggestMoments(text ?? "", { now, clock, withTime: !dateOnly }) : [];
  const current = Math.min(active, options.length - 1);
  const reading = text?.trim() ? readMoment(text, { now }) : null;
  const problem = text?.trim() && !open && (!reading || (dateOnly && !reading.date)) ? "看不懂这个时间，换个说法，或者写成 2026-12-25" : null;

  const accept = (moment: Moment | null) => {
    setValue(moment);
    setText(null);
    setOpen(false);
  };
  const commit = () => {
    setOpen(false);
    if (text === null) return;
    if (!text.trim()) { accept(null); return; }
    if (reading && (!dateOnly || reading.date)) accept(dateOnly ? { date: reading.date, time: null } : reading);
  };
  return (
    <Shell {...props} label={label} hideLabel={props.hideLabel ?? !props.label} ids={ids} boxRef={box} icon="calendar" problem={problem} filled={!!shown}
      onClear={() => accept(null)} formValue={value ? [value.date, value.time].filter(Boolean).join("T") : null}
      popover={(
        <Popover open={open && !!options.length} anchor={box} onClose={() => setOpen(false)} label={label} takeFocus={false} matchWidth role="presentation">
          <div role="listbox" id={`${id}-list`} aria-label={label} className="du-calendar-options">
            {options.map((option, index) => (
              <div key={option.key} id={`${id}-${index}`} role="option" aria-selected={index === current} className="du-calendar-option"
                onPointerMove={() => setActive(index)} onPointerDown={(event) => event.preventDefault()} onClick={() => accept(option.moment)}>
                <span>{option.label}</span><span className="du-calendar-option-detail">{option.detail}</span>
              </div>
            ))}
          </div>
        </Popover>
      )}>
      <input className="du-calendar-input" role="combobox" aria-expanded={open && !!options.length} aria-controls={`${id}-list`} aria-autocomplete="list" autoComplete="off"
        aria-activedescendant={open && options.length ? `${id}-${current}` : undefined} aria-label={label} aria-invalid={!!(props.error ?? problem) || undefined}
        aria-describedby={ids.note} value={shown} placeholder={placeholder} disabled={disabled} readOnly={readOnly} required={props.required}
        onFocus={(event) => { if (!readOnly) { event.currentTarget.select(); setOpen(true); setActive(0); } }}
        onClick={() => { if (!readOnly) setOpen(true); }}
        onBlur={commit}
        onChange={(event) => { setText(event.target.value); setOpen(true); setActive(0); }}
        onKeyDown={(event) => {
          if (isComposing(event) || readOnly) return;
          if (event.key === "ArrowDown" || event.key === "ArrowUp") {
            event.preventDefault();
            if (!open) { setOpen(true); return; }
            if (options.length) setActive((current + (event.key === "ArrowDown" ? 1 : options.length - 1)) % options.length);
          } else if (event.key === "Enter" && open && options[current]) {
            event.preventDefault();
            accept(options[current].moment);
          } else if (event.key === "Escape" && (open || text !== null)) {
            // 第一次关上候选，第二次放弃正在写的内容。
            event.preventDefault();
            event.stopPropagation();
            if (open) setOpen(false); else setText(null);
          }
        }} />
      {text !== null && reading && !dateOnly && open && <span className="du-calendar-box-tag" aria-live="polite">{describeMoment(reading, now, clock)}</span>}
    </Shell>
  );
}
