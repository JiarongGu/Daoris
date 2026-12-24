import { useNow as useClock } from "../foundation/hooks.ts";

export { useAnnouncer } from "../foundation/announce.ts";
export { useControlled, useLatest as useEvent, useTypeahead, useWidth } from "../foundation/hooks.ts";
export { findByPrefix } from "../foundation/search.ts";
export { commandKey, cx, isComposing as composing } from "../foundation/utils.ts";

/** 每分钟更新一次的现在，让“几分钟前”自己走。传了固定时间就不走。 */
export function useNow<T>(fixed: T | undefined): T | number {
  const now = useClock(fixed === undefined ? 60_000 : 0);
  return fixed ?? now;
}
