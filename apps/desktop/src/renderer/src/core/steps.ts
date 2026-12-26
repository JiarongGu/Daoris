// The steps an agent sets itself, and how far it has got with them. One that keeps no such list has none.
import { nativeChatTaskListTool, normalizeNativeChatTaskList, normalizeToolInput } from "@daoris/refs/orca-tools";
import type { Item } from "@daoris/refs/orca";
import type { PlanItem, RunState } from "@daoris/ui/conversation";

const states: Record<string, RunState> = { pending: "queued", in_progress: "running", completed: "done", skipped: "stopped", failed: "failed" };
/** Claude's newer programs tell every step, and every change to one, by itself. Orca reads only lists that come whole. */
const single = /^Task(Create|Update|Get|List)$/;

export const keepsSteps = (name: string) => nativeChatTaskListTool(name) !== null || single.test(name);

export function stepsIn(rows: readonly Item[] = []): PlanItem[] {
  let steps: PlanItem[] = [];
  for (const { body, agentId } of rows) {
    if (agentId) continue;
    // A list that is done with goes when something else is asked.
    if (body.kind === "message" && body.role === "user" && steps.every(({ state }) => state === "done")) steps = [];
    if (body.kind !== "tool-call" || body.state === "failed") continue;
    const list = normalizeNativeChatTaskList(body.name, body.input);
    if (list && (list.tasks.length || body.state !== "running")) steps = list.tasks.map(({ content, activeForm, status }, at) => ({ id: String(at), title: content, state: states[status] ?? "queued", now: activeForm === content ? undefined : activeForm }));
    if (!single.test(body.name)) continue;
    const { subject, taskId, status } = normalizeToolInput(body.input) as Partial<Record<string, string>>, [, made] = /#(\w+)/.exec(body.output?.head ?? "") ?? [];
    if (body.name === "TaskCreate" && subject && made) steps = [...steps, { id: made, title: subject, state: "queued" }];
    if (body.name === "TaskUpdate") steps = status === "deleted" ? steps.filter(({ id }) => id !== taskId) : steps.map(step => step.id === taskId ? { ...step, title: subject ?? step.title, state: states[status ?? ""] ?? step.state } : step);
  }
  return steps;
}
