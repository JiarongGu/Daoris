// The mark of a state. Its shape alone tells the states apart, so it reads without colour; the words stand beside it or are given as its label.
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Icon, type IconName, type IconSize } from "../../foundation/icon.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { useWords } from "../provider";
import type { RunState } from "../types";
import "../base.css";

const icons: Record<Exclude<RunState, "running">, IconName> = {
  queued: "circleDashed", idle: "circle", waiting: "clock", "needs-you": "diamond", done: "check", failed: "warning", stopped: "circleStop",
};

export function StateMark({ state, label, size = "sm", className, style, ref }: { state: RunState | "refused"; /** 旁边没有文字说明时打开，朗读这个状态。 */ label?: boolean; size?: IconSize } & RootProps<HTMLSpanElement>) {
  const words = useWords(), shown = state === "refused" ? "stopped" : state;
  const said = state === "refused" ? words.permission.refused : words.states[shown];
  return <span style={style} ref={ref} className={cx("du-conversation-mark", className)} data-state={shown} role={label ? "img" : undefined} aria-label={label ? said : undefined} aria-hidden={label ? undefined : true}>
    {shown === "running" ? <Spinner size={size} /> : <Icon name={icons[shown]} size={size} />}
  </span>;
}
