import { reasonOf } from "../../foundation/utils.ts";

export { clamp, cx, hueOf, isComposing, isThenable, moveItem as arrayMove, newId as nextId } from "../../foundation/utils.ts";

export const failedText = "没有成功，请再试一次";
export const messageOf = (reason: unknown, fallback = failedText): string => reasonOf(reason, fallback);

export function hasModifier(event: { ctrlKey: boolean; metaKey: boolean; altKey: boolean }): boolean {
  return event.ctrlKey || event.metaKey || event.altKey;
}
