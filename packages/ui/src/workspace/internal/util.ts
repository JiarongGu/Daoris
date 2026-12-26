export { clamp, cx, hueOf, isComposing, isThenable, moveItem as arrayMove, newId as nextId, reasonOf as messageOf } from "../../foundation/utils.ts";

export function hasModifier(event: { ctrlKey: boolean; metaKey: boolean; altKey: boolean }): boolean {
  return event.ctrlKey || event.metaKey || event.altKey;
}
