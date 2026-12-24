export { formatBytes, formatClock as formatTime, type ClockFormat as TimeFormat } from "../../foundation/format.ts";

/** “1:03:05.2”“3:05”“65”“1：05” → 秒；读不懂时返回 null。 */
export function parseTime(text: string): number | null {
  const parts = text.trim().replaceAll("：", ":").replaceAll(",", ".").split(":");
  if (!parts[0] || parts.length > 3) return null;
  let seconds = 0;
  for (const [index, part] of parts.entries()) {
    const last = index === parts.length - 1;
    if (!(last ? /^\d+(\.\d*)?$/ : /^\d+$/).test(part)) return null;
    const value = Number(part);
    if (index > 0 && value >= 60) return null;
    seconds = seconds * 60 + value;
  }
  return seconds;
}
