// The mark of a state. Its shape alone tells the states apart, so it reads without colour; the words stand beside it or are given as its label.
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import type { IconSize } from "../../foundation/Icon.tsx";
import { StateMark as WorkMark } from "../../foundation/Status.tsx";
import type { WorkState } from "../../foundation/words.tsx";
import { useWords } from "../ConversationProvider";
import type { RunState } from "../types";
import "../base.css";

/** 对话里的处境各是哪一种工作状态。记号和颜色都从基础组来，这里只说得更细。 */
const work: Record<RunState, WorkState> = { idle: "draft", queued: "queued", waiting: "queued", running: "running", "needs-you": "waiting", done: "done", failed: "failed", stopped: "cancelled" };

export function StateMark({ state, label, size = "sm", className, style, ref }: { state: RunState | "refused"; /** 旁边没有文字说明时打开，朗读这个状态。 */ label?: boolean; size?: IconSize } & RootProps<HTMLSpanElement>) {
  const words = useWords(), shown = state === "refused" ? "stopped" : state;
  const said = state === "refused" ? words.permission.refused : words.states[shown];
  return <WorkMark ref={ref} style={style} className={cx("du-conversation-mark", className)} data-state={shown} state={work[shown]} label={said} iconOnly size={size} aria-hidden={label ? undefined : true} />;
}
