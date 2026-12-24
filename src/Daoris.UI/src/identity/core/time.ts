export { momentOf as toTime } from "../../foundation/format.ts";

/** 倒数用的表：4:05、1:02:09。不足一秒也算一秒，走到零才是真的到了。 */
export function countdown(ms: number): string {
  const all = Math.max(0, Math.ceil(ms / 1000)), hours = Math.floor(all / 3600), minutes = Math.floor(all / 60) % 60, seconds = String(all % 60).padStart(2, "0");
  return hours ? `${hours}:${String(minutes).padStart(2, "0")}:${seconds}` : `${minutes}:${seconds}`;
}
