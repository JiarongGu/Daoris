import { createContext, useContext, useMemo, type ReactNode } from "react";
import { useNow as useClock } from "../../foundation/hooks.ts";
import type { Clock, DateText, Weekday } from "../core/dates.ts";
import type { DayMark } from "../core/lunar.ts";
import { localZone, todayIn } from "../core/zones.ts";

export type CalendarSettings = {
  /** 一周从哪天开始，默认周一 */
  weekStart: Weekday;
  /** 显示时间用的时区，默认是系统的 */
  timeZone: string;
  /** 24 小时制或上午下午 */
  clock: Clock;
  /** 日期格里显示农历、节气和节日 */
  lunar: boolean;
  /** 放假与调休 */
  marks: readonly DayMark[];
  /** 现在的毫秒数。测试和截图时可以固定 */
  now: () => number;
};

const DEFAULTS: CalendarSettings = {
  weekStart: 1, timeZone: localZone(), clock: 24, lunar: false, marks: [], now: () => Date.now(),
};

const Context = createContext<CalendarSettings>(DEFAULTS);

/** 给里面所有的日期组件统一设定。组件自己的属性优先，嵌套时只覆盖写了的几项。 */
export function CalendarProvider({ children, ...given }: Partial<CalendarSettings> & { children: ReactNode }) {
  const outer = useContext(Context);
  const { weekStart, timeZone, clock, lunar, marks, now } = given;
  const value = useMemo<CalendarSettings>(() => ({
    weekStart: weekStart ?? outer.weekStart, timeZone: timeZone ?? outer.timeZone, clock: clock ?? outer.clock,
    lunar: lunar ?? outer.lunar, marks: marks ?? outer.marks, now: now ?? outer.now,
  }), [outer, weekStart, timeZone, clock, lunar, marks, now]);
  return <Context value={value}>{children}</Context>;
}

export function useCalendarSettings(): CalendarSettings {
  return useContext(Context);
}

/** 会走的现在。对齐到整分（或整秒）刷新，页面藏起来再回来时立即校正。 */
export function useNow(step = 60_000): number {
  const { now } = useCalendarSettings();
  const tick = useClock(step);
  // 钟只负责叫醒，几点由设置里的 now 说：演示和测试会给固定的时间。
  // eslint-disable-next-line react-hooks/exhaustive-deps
  return useMemo(() => now(), [now, tick]);
}

export function useToday(timeZone?: string): DateText {
  const settings = useCalendarSettings();
  return todayIn(timeZone ?? settings.timeZone, useNow());
}
