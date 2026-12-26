/* 从空档里约一个时间：左边挑日子，右边挑时刻。 */
import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useCalendarWords } from "./words.ts";
import { useMemo, useState, type ReactNode } from "react";
import { Button } from "../foundation/Button.tsx";
import { dateOf, formatDate, formatTime, monthOf, timeOf, type Clock, type DateText, type MonthText } from "./core/dates.ts";
import type { Span } from "./core/hours.ts";
import { convertWall, zoneCity } from "./core/zones.ts";
import { Calendar } from "./Calendar.tsx";
import { useControlled } from "./parts/hooks.ts";
import { useCalendarSettings, useToday } from "./parts/Settings.tsx";
import { ZonePicker } from "./ZonePicker.tsx";
import "./styles/base.css";
import "./styles/month.css";

export type Slot = Span & {
  /** 还剩几个位置，0 就是满了。不写就不显示 */
  left?: number;
  note?: string;
};

export type SlotPickerProps = {
  slots: readonly Slot[];
  /** slots 写的是哪个时区的时间 */
  zone: string;
  value?: Span | null;
  defaultValue?: Span | null;
  onChange?: (slot: Slot | null) => void;
  /** 确认按钮。不写就选中即生效 */
  onConfirm?: (slot: Slot) => void | Promise<void>;
  confirmLabel?: string;
  /** 换月份时去取那个月的空档 */
  onMonthChange?: (month: MonthText) => void;
  loading?: boolean;
  error?: ReactNode;
  onRetry?: () => void;
  clock?: Clock;
} & RootProps;

type LocalSlot = { slot: Slot; date: DateText; time: string; full: boolean };

export function SlotPicker(props: SlotPickerProps) {
  const w = useCalendarWords();
  const settings = useCalendarSettings();
  const { slots, zone, onConfirm, confirmLabel = w.confirmBooking, loading, error, onRetry, clock = settings.clock } = props;
  const today = useToday();
  const [viewer, setViewer] = useState(settings.timeZone);
  const [value, setValue] = useControlled<Span | null>(props.value, props.defaultValue ?? null, (next) => props.onChange?.(next && (slots.find((slot) => slot.start === next.start) ?? next)));
  const [picked, setPicked] = useState<DateText | null>(null);
  const [state, setState] = useState<"idle" | "sending" | "done" | "failed">("idle");
  const byDate = useMemo(() => {
    const map = new Map<DateText, LocalSlot[]>();
    for (const slot of slots) {
      const wall = convertWall(slot.start, zone, viewer);
      const list = map.get(dateOf(wall)) ?? [];
      list.push({ slot, date: dateOf(wall), time: timeOf(wall), full: slot.left === 0 });
      map.set(dateOf(wall), list);
    }
    for (const list of map.values()) list.sort((a, b) => a.time.localeCompare(b.time));
    return map;
  }, [slots, zone, viewer]);
  const chosenDay = value ? dateOf(convertWall(value.start, zone, viewer)) : null;
  const firstOpen = [...byDate.keys()].sort().find((date) => date >= today && byDate.get(date)!.some((item) => !item.full));
  const day = picked ?? chosenDay ?? firstOpen ?? null;
  const list = day ? byDate.get(day) ?? [] : [];
  const parts = [
    { name: w.morning, items: list.filter((item) => item.time < "12:00") },
    { name: w.afternoon, items: list.filter((item) => item.time >= "12:00" && item.time < "18:00") },
    { name: w.evening, items: list.filter((item) => item.time >= "18:00") },
  ].filter((part) => part.items.length);
  const nextDay = day ? [...byDate.keys()].sort().find((date) => date > day && byDate.get(date)!.some((item) => !item.full)) : undefined;
  const current = value && slots.find((slot) => slot.start === value.start);

  const confirm = async () => {
    if (!current || !onConfirm) return;
    setState("sending");
    try {
      await onConfirm(current);
      setState("done");
    } catch {
      setState("failed");
    }
  };
  return (
    <div style={props.style} ref={props.ref} className={cx("du-calendar-slots", props.className)} aria-busy={loading || undefined}>
      <div className="du-calendar-slots-days">
        <Calendar value={day} label={w.bookableDays} min={today} defaultMonth={monthOf(day ?? today)} onMonthChange={props.onMonthChange}
          isDisabled={(date) => (loading ? w.readingSlots : byDate.has(date) ? (byDate.get(date)!.every((item) => item.full) ? w.dayBooked : false) : w.noSlotsDay)}
          onChange={(date) => { if (date) { setPicked(date); if (value && date !== chosenDay) setValue(null); setState("idle"); } }} />
        <ZonePicker value={viewer} onChange={setViewer} label={w.whoseTime} hideLabel quiet size="sm" />
      </div>
      <div className="du-calendar-slots-times">
        <h4 className="du-calendar-slots-title">{day ? formatDate(w, day, "medium") : w.pickDay}{viewer !== zone && <span>{zoneCity(w, viewer)}{w.time}</span>}</h4>
        {error ? (
          <div className="du-calendar-state" role="alert"><span>{error}</span>{onRetry && <Button size="sm" onClick={onRetry}>{w.tryAgain}</Button>}</div>
        ) : loading ? (
          <div className="du-calendar-slot-grid" aria-label={w.readingSlots}>{Array.from({ length: 8 }, (_, index) => <span key={index} className="du-calendar-skeleton" />)}</div>
        ) : !parts.length ? (
          <div className="du-calendar-state">
            <span>{day ? w.dayNoSlots : w.monthNoSlots}</span>
            {nextDay && <Button size="sm" onClick={() => setPicked(nextDay)}>{w.see}{formatDate(w, nextDay, "medium")}</Button>}
          </div>
        ) : (
          <div className="du-calendar-slots-list">
            {parts.map((part) => (
              <div key={part.name} role="group" aria-label={part.name}>
                <span className="du-calendar-caption">{part.name}</span>
                <div className="du-calendar-slot-grid">
                  {part.items.map(({ slot, time, full }) => (
                    <button key={slot.start} type="button" className="du-calendar-slot" aria-pressed={slot.start === value?.start} disabled={full || state === "sending"} title={full ? w.bookedUp : slot.note}
                      onClick={() => { setPicked(null); setValue(slot.start === value?.start ? null : slot); setState("idle"); }}>
                      {formatTime(w, time, clock)}
                      {slot.left !== undefined && <span>{full ? w.full : w.left(slot.left)}</span>}
                    </button>
                  ))}
                </div>
              </div>
            ))}
          </div>
        )}
        {onConfirm && (
          <div className="du-calendar-slots-foot" aria-live="polite">
            <span data-tone={state === "failed" ? "danger" : undefined}>
              {state === "done" ? w.booked : state === "failed" ? w.notBooked : current ? `${formatDate(w, chosenDay!, "medium")} ${formatTime(w, timeOf(convertWall(current.start, zone, viewer)), clock)} – ${formatTime(w, timeOf(convertWall(current.end, zone, viewer)), clock)}` : w.noTimeYet}
            </span>
            <Button size="sm" variant="solid" busy={state === "sending"} busyLabel={w.booking} disabled={!current || state === "done"} onClick={confirm}>{confirmLabel}</Button>
          </div>
        )}
      </div>
    </div>
  );
}
