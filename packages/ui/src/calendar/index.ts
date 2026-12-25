import "./styles/base.css";
import "./styles/month.css";
import "./styles/schedule.css";
import "./styles/planning.css";

export { CalendarProvider, useCalendarSettings, useNow, useToday, type CalendarSettings } from "./parts/settings.tsx";
export type { FieldProps, FieldSize } from "./parts/Shell.tsx";

export { Calendar, type CalendarProps, type DayDot } from "./Calendar.tsx";
export {
  comingRanges, DateField, DateRangeField, DateTimeField, pastRanges,
  type DateFieldProps, type DatePreset, type DateRangeFieldProps, type DateRangePreset, type DateTimeFieldProps,
} from "./DateField.tsx";
export {
  DurationField, TimeColumns, TimeField, TimeRangeField,
  type DurationFieldProps, type TimeColumnsProps, type TimeFieldProps, type TimeRangeFieldProps,
} from "./TimeField.tsx";
export { MomentInput, type MomentInputProps } from "./MomentInput.tsx";
export { ZonePicker, type ZonePickerProps } from "./ZonePicker.tsx";
export { commonTimes, ZonePlanner, type PlannerPlace, type ZonePlannerProps } from "./ZonePlanner.tsx";
export { RecurrenceEditor, RecurrenceField, type RecurrenceEditorProps, type RecurrenceFieldProps } from "./Recurrence.tsx";
export { HoursGrid, WeeklyHours, type HoursGridProps, type WeeklyHoursProps } from "./Hours.tsx";
export { SlotPicker, type Slot, type SlotPickerProps } from "./SlotPicker.tsx";
export { Scheduler, ScopeDialog, useSchedule, type SchedulerProps, type ScheduleView, type ScopeDialogProps } from "./Scheduler.tsx";
export { EventDetails, EventEditor, type EventDetailsProps, type EventEditorProps } from "./EventEditor.tsx";
export type { Resource } from "./scheduler/shared.tsx";
export {
  applyTimelineChange, brokenLinks, overloadedDays, Timeline,
  type TimelineChange, type TimelineItem, type TimelineProps, type TimelineRow, type TimelineZoom,
} from "./Timeline.tsx";
export { ActivityCalendar, type ActivityCalendarProps } from "./Activity.tsx";
export { Countdown, RelativeTime, type CountdownProps, type RelativeTimeProps } from "./Relative.tsx";

export * from "./core/dates.ts";
export * from "./core/zones.ts";
export * from "./core/lunar.ts";
export * from "./core/moments.ts";
export * from "./core/recurrence.ts";
export * from "./core/hours.ts";
export * from "./core/events.ts";
export * from "./core/ics.ts";
