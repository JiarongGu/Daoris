/* 撤销。标记和外面改写的内容浏览器记不住，所以这里自己记。连着打的字合成一步。 */
import { sameDraft } from "./draft.ts";
import type { PromptDraft } from "../types.ts";

export interface Snapshot { draft: PromptDraft; start: number; end: number }

const LIMIT = 200;
const PAUSE = 900;

export class UndoStack {
  private past: Snapshot[] = [];
  private future: Snapshot[] = [];
  private kind = "";
  private last = 0;

  /** 改动之前的样子。join 相同且隔得不久的并进上一步。 */
  record(before: Snapshot, join = "", now = Date.now()): void {
    const joined = join !== "" && join === this.kind && now - this.last < PAUSE && this.past.length > 0;
    this.kind = join;
    this.last = now;
    this.future = [];
    if (joined) return;
    this.past.push(before);
    if (this.past.length > LIMIT) this.past.shift();
  }

  /** 下一次改动另起一步：光标移走了、粘贴了、离开了。 */
  seal(): void { this.kind = ""; }

  back(current: Snapshot): Snapshot | undefined { return this.move(this.past, this.future, current); }
  forward(current: Snapshot): Snapshot | undefined { return this.move(this.future, this.past, current); }

  private move(from: Snapshot[], to: Snapshot[], current: Snapshot): Snapshot | undefined {
    this.seal();
    let next = from.pop();
    // 内容一样的一步等于没有动，继续往前找。
    while (next && sameDraft(next.draft, current.draft)) next = from.pop();
    if (next) to.push(current);
    return next;
  }
}
