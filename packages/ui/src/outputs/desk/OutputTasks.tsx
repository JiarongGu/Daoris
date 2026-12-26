// 后台任务单独一处看：放在输入框上面，回复结束了它们还在。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { TextButton, IconButton } from "../../foundation/Button.tsx";
import { Pressable } from "../../foundation/Pressable.tsx";
import { Duration } from "../../foundation/Time.tsx";
import { useLastLine } from "../core/facts.ts";
import { isLive, isTrouble } from "../core/gather.ts";
import { ActProblem, useOutputActs } from "../parts/Acts.tsx";
import { OutputMark } from "../parts/Mark.tsx";
import { useOutputs } from "../OutputsProvider.tsx";
import type { OutputItem } from "../types.ts";
import { useWords } from "../words.ts";
import "../styles/parts.css";
import "../styles/reply.css";

function Task({ item, active, onOpen }: { item: OutputItem; active: boolean; onOpen: () => void }) {
  const words = useWords();
  const line = useLastLine(item);
  const acting = useOutputActs(item);
  const { can, run, act } = acting, live = isLive(item);
  return (
    <li data-active={active || undefined} data-state={item.state}>
      <div>
        <Pressable className="du-outputs-task" aria-label={`${item.title}，${words.states[item.state]}`} aria-current={active || undefined} onPress={onOpen}>
          <OutputMark item={item} size="sm" /><span className="du-outputs-task-title">{item.title}</span>
          <span className="du-outputs-ellipsis du-outputs-task-line">{live ? line : item.error ?? words.states[item.state]}</span>
          {item.startedAt !== undefined && <Duration since={item.startedAt} until={live ? undefined : item.endedAt} />}
        </Pressable>
        {can.stop && <IconButton size="xs" icon="stop" label={`${words.stop} ${item.title}`} busy={act.busy === "stop"} onClick={() => void run.stop()} />}
        {can.retry && <IconButton size="xs" icon="refresh" label={`${words.retry} ${item.title}`} busy={act.busy === "retry"} onClick={() => void run.retry()} />}
      </div>
      <ActProblem acting={acting} />
    </li>
  );
}

/** 正在后台跑的，和刚没成、还没看过的。没有就不占地方。 */
export function OutputTasks({ most = 2, className, style, ref }: { /** 最多列几项，其余到面板里看。 */ most?: number } & RootProps<HTMLElement>) {
  const words = useWords();
  const { items, unseen, current, shown, open, list } = useOutputs();
  const tasks = items.filter((item) => item.background && (isLive(item) || isTrouble(item) && unseen.has(item.id)));
  if (!tasks.length) return null;
  const rest = tasks.length - most;
  return (
    <section style={style} ref={ref} className={cx("du-outputs-tasks", className)} aria-label={words.tasks}>
      <ul>{tasks.slice(-most).map((item) => <Task key={item.id} item={item} active={shown && current?.id === item.id} onOpen={() => open(item.id)} />)}</ul>
      {rest > 0 && <TextButton tone="neutral" onClick={() => list({ section: "background" })}>{words.moreTasks(rest)}</TextButton>}
    </section>
  );
}
