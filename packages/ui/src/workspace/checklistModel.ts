import type { Person, TimeInput } from "./types.ts";

export interface ChecklistItem {
  id: string;
  text: string;
  done: boolean;
  note?: string;
  assignee?: Person;
  due?: TimeInput;
  /** 不能勾选的原因，例如「等审核通过」。 */
  locked?: string;
}

/** 这次改了什么。整份新清单同时给出，两种保存方式都方便。 */
export type ChecklistChange =
  | { type: "toggle"; id: string; done: boolean }
  | { type: "add"; items: ChecklistItem[]; index: number }
  | { type: "edit"; id: string; text: string }
  | { type: "assign"; id: string; assignee: Person | undefined }
  | { type: "move"; id: string; from: number; to: number }
  | { type: "remove"; item: ChecklistItem; index: number }
  | { type: "restore"; item: ChecklistItem; index: number };

export function applyChecklistChange(items: readonly ChecklistItem[], change: ChecklistChange): ChecklistItem[] {
  switch (change.type) {
    case "toggle":
      return items.map((item) => (item.id === change.id ? { ...item, done: change.done } : item));
    case "edit":
      return items.map((item) => (item.id === change.id ? { ...item, text: change.text } : item));
    case "assign":
      return items.map((item) => (item.id === change.id ? { ...item, assignee: change.assignee } : item));
    case "remove":
      return items.filter((item) => item.id !== change.item.id);
    case "add":
      return [...items.slice(0, change.index), ...change.items, ...items.slice(change.index)];
    case "restore":
      return items.some((item) => item.id === change.item.id)
        ? items.slice()
        : [...items.slice(0, change.index), change.item, ...items.slice(change.index)];
    case "move": {
      const next = items.filter((item) => item.id !== change.id);
      const moved = items.find((item) => item.id === change.id);
      if (moved) next.splice(change.to, 0, moved);
      return next;
    }
  }
}

const BULLET = /^\s*(?:[-*+•·]|\d+[.)、]|[（(]\d+[)）])\s*/;
const BOX = /^\[( |x|X)\]\s*/;

/** 把粘贴的多行文字拆成条目，认得项目符号、编号和 [x] 勾选。 */
export function parseChecklist(text: string): Array<{ text: string; done: boolean }> {
  return text.split(/\r?\n/).flatMap((line) => {
    const bare = line.replace(BULLET, "").trim();
    const box = BOX.exec(bare);
    const body = bare.replace(BOX, "").trim();
    return body ? [{ text: body, done: box !== null && box[1] !== " " }] : [];
  });
}
