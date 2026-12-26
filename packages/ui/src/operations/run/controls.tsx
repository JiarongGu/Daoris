// 对一次运行能做的事。宿主给了回调，运行又说此刻能做，才画出来。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useWords } from "../settings.tsx";
import type { Handled, RunAct, RunData, RunHandlers } from "../types.ts";
import { useAct, type Acting } from "../parts/act.ts";
import { Problem } from "../parts/bits.tsx";
import { Button, ButtonGroup, Icon, IconButton, Menu, type IconName, type MenuEntry } from "../parts/shared.ts";
import "../base.css";
import "./run.css";

export const actIcon: Record<RunAct, IconName> = {
  start: "play", pause: "pause", resume: "play", stop: "stop", "take-over": "keyboard", "give-back": "undo", move: "external", switch: "swap", retry: "refresh", archive: "archive",
};

/** 每个动作对应哪个回调。宿主没给的就没有。 */
export function runActs(run: Pick<RunData, "id" | "actions">, on: RunHandlers): Partial<Record<RunAct, () => Handled>> {
  const all: Record<RunAct, ((id: string) => Handled) | undefined> = {
    start: on.onStart, pause: on.onPause && ((id) => on.onPause!(id, "step")), resume: on.onResume && ((id) => on.onResume!(id)), stop: on.onStop,
    "take-over": on.onTakeOver, "give-back": on.onGiveBack, move: on.onMove, switch: on.onSwitch, retry: on.onRetry, archive: on.onArchive,
  };
  const out: Partial<Record<RunAct, () => Handled>> = {};
  for (const [act, handler] of Object.entries(all) as [RunAct, ((id: string) => Handled) | undefined][]) {
    if (handler && (run.actions?.includes(act) ?? true)) out[act] = () => handler(run.id);
  }
  return out;
}

/** 最该做的那一件排第一。 */
const lead: readonly RunAct[] = ["give-back", "resume", "start", "retry", "pause", "switch"];

export interface RunControlsProps extends RunHandlers, RootProps {
  run: RunData;
  /** full 带字，用在会话头部；compact 只有图标，用在列表里。 */
  variant?: "full" | "compact";
  /** 和别处共用一份“正在进行”。列表里的一行用它。 */
  acting?: Acting;
}

export function RunControls({ run, variant = "full", acting, className, style, ref, ...on }: RunControlsProps) {
  const words = useWords(), own = useAct(), act = acting ?? own, full = variant === "full";
  const acts = runActs(run, on), first = lead.find((one) => acts[one] && (one !== "switch" || run.phase === "limited"));
  const press = (one: RunAct) => act.run(one, acts[one]!);
  const beside = full && acts["take-over"] && first !== "give-back";
  const answer = run.phase === "needs-you" && on.onOpen;

  const entries: (MenuEntry | false | undefined)[] = [
    first === "pause" && !!on.onPause && { id: "now", label: words.pauseNow, description: words.pauseNowDetail, icon: <Icon name="pause" />, onSelect: () => act.run("pause", () => on.onPause!(run.id, "now")) },
    ...(["take-over", "switch", "move", "retry"] as const).map((one) => !!acts[one] && one !== first && !(one === "take-over" && beside) && {
      id: one, label: words.acts[one], description: words.actDetails[one], icon: <Icon name={actIcon[one]} />, onSelect: () => press(one),
    }),
    { type: "separator" },
    !!acts.stop && { id: "stop", label: words.acts.stop, description: words.actDetails.stop, icon: <Icon name="stop" />, danger: true, onSelect: () => press("stop") },
    !!acts.archive && { id: "archive", label: words.acts.archive, icon: <Icon name="archive" />, onSelect: () => press("archive") },
  ];
  const listed = entries.filter((entry): entry is MenuEntry => !!entry), more = listed.some((entry) => entry.type !== "separator");
  const size = full ? "md" : "sm", waiting = act.busy !== undefined;
  if (!first && !more && !answer) return null;

  const main = first && (full
    ? <Button size={size} variant={first === "pause" ? "outline" : answer ? "outline" : "solid"} icon={actIcon[first]} busy={act.busy === first} disabled={waiting && act.busy !== first}
        hint={words.actDetails[first]} onClick={() => press(first)}>{words.acts[first]}</Button>
    : <IconButton size={size} icon={actIcon[first]} label={words.acts[first]} busy={act.busy === first} disabled={waiting && act.busy !== first} onClick={() => press(first)} />);
  const menu = more && (
    <Menu label={words.moreFor(run.title)} align="end" entries={listed} trigger={
      <IconButton size={size} variant={full ? "outline" : "ghost"} icon="more" label={words.more} busy={waiting && act.busy !== first && act.busy !== "take-over"} />} />
  );
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-controls", className)} data-variant={variant}>
      {answer && (full ? <Button size={size} variant="solid" icon="chat" onClick={() => answer(run.id)}>{words.answer}</Button> : <IconButton size={size} icon="chat" tone="accent" label={words.answer} onClick={() => answer(run.id)} />)}
      {full && main && more ? <ButtonGroup label={words.controls} attached={false}>{main}{beside && <Button size={size} icon="keyboard" busy={act.busy === "take-over"} disabled={waiting && act.busy !== "take-over"} hint={words.actDetails["take-over"]} onClick={() => press("take-over")}>{words.acts["take-over"]}</Button>}{menu}</ButtonGroup> : <>{main}{menu}</>}
      {!acting && act.error && <Problem onClose={act.clear}>{act.error}</Problem>}
    </div>
  );
}
