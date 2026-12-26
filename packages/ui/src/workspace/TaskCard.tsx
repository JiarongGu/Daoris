import type { RootProps } from "../foundation/utils.ts";
import { fullTime } from "../foundation/format.ts";
import { useWords } from "../foundation/words.tsx";
import { useWorkspaceWords } from "./words.ts";
import type { ReactNode } from "react";
import { Icon } from "../foundation/icon.tsx";
import type { Hue, Person, TimeInput } from "./types.ts";
import { AvatarStack } from "./People.tsx";
import { PriorityMark } from "./StatusPicker.tsx";
import type { Priority } from "./StatusPicker.tsx";
import { cx, hueOf } from "./internal/util.ts";
import { dueInfo } from "./internal/time.ts";
import { useNow } from "./internal/hooks.ts";
import "./styles/base.css";
import "./styles/board.css";

export interface TaskLabel {
  id: string;
  name: string;
  hue?: Hue;
}

export interface TaskData {
  id: string;
  title: string;
  summary?: string;
  /** 使用方自己的编号或来源，例如「场地」「第 12 号」。 */
  reference?: string;
  priority?: Priority;
  labels?: readonly TaskLabel[];
  due?: TimeInput;
  assignees?: readonly Person[];
  checklist?: { done: number; total: number };
  comments?: number;
  attachments?: number;
  /** 卡住的原因；写了就显眼地显示。 */
  blocked?: string;
  completed?: boolean;
}

export interface TaskCardProps extends RootProps<HTMLElement> {
  task: TaskData;
  density?: "compact" | "comfortable";
  selected?: boolean;
  /** 正在保存或移动。 */
  busy?: boolean;
  /** 正被拿起。 */
  lifted?: boolean;
  onOpen?: (id: string) => void;
  /** 右上角的动作，例如菜单。 */
  actions?: ReactNode;
  /** 用自己的控件代替右下角的头像，例如 AssigneePicker。 */
  assignee?: ReactNode;
  footer?: ReactNode;
  now?: TimeInput;
}

/** 一件事的卡片。可以单独使用，也是 TaskBoard 的默认卡面。 */
export function TaskCard({
  task, density = "comfortable", selected = false, busy = false, lifted = false, onOpen, actions, assignee, footer, now, className, style, ref,
}: TaskCardProps) {
  const w = useWorkspaceWords(), { locale } = useWords();
  const at = useNow(now);
  const due = task.due === undefined ? null : dueInfo(task.due, at, w, locale);
  const roomy = density === "comfortable";
  const { checklist } = task;
  const allDone = checklist !== undefined && checklist.total > 0 && checklist.done >= checklist.total;
  const people = assignee ?? (task.assignees && task.assignees.length > 0
    ? <AvatarStack people={task.assignees} max={3} size={roomy ? "sm" : "xs"} label={w.assignee} />
    : null);
  const urgent = task.priority && task.priority !== "normal" ? task.priority : null;
  const hasMeta = Boolean(due || checklist || task.comments || task.attachments || people || urgent);

  return (
    <article style={style} ref={ref}
      className={cx("du-workspace-root", "du-workspace-card", className)}
      data-density={density}
      data-selected={selected || undefined}
      data-pending={busy || undefined}
      data-lifted={lifted || undefined}
      data-completed={task.completed || undefined}
      aria-busy={busy || undefined}
    >
      {(task.reference || (roomy && task.labels && task.labels.length > 0)) && (
        <div className="du-workspace-card-top">
          {task.reference && <span className="du-workspace-card-reference">{task.reference}</span>}
          {roomy && task.labels?.map((label) => (
            <span key={label.id} className="du-workspace-label" data-hue={label.hue ?? hueOf(label.id)}>{label.name}</span>
          ))}
        </div>
      )}
      <div className="du-workspace-card-title">
        {task.completed && <Icon name="success" className="du-workspace-card-done" label={w.completed} />}
        {onOpen
          ? <button type="button" data-du-drag="" onClick={() => onOpen(task.id)}>{task.title}</button>
          : <span>{task.title}</span>}
      </div>
      {actions && <div className="du-workspace-card-actions">{actions}</div>}
      {roomy && task.summary && <p className="du-workspace-card-summary">{task.summary}</p>}
      {task.blocked && (
        <p className="du-workspace-card-blocked">
          <Icon name="warning" size="sm" />
          <span><span className="du-foundation-hidden">{w.blocked}</span>{task.blocked}</span>
        </p>
      )}
      {hasMeta && (
        <div className="du-workspace-card-meta">
          {urgent && <PriorityMark priority={urgent} />}
          {due && task.due !== undefined && (
            <span className="du-workspace-meta" data-due={task.completed ? "later" : due.state} title={fullTime(task.due, locale)}>
              <Icon name="calendar" size="sm" />
              <span className="du-foundation-hidden">{w.dueBy}</span>
              {due.label}
            </span>
          )}
          {checklist && checklist.total > 0 && (
            <span className="du-workspace-meta" data-done={allDone || undefined} aria-label={w.listDone(checklist.done, checklist.total)} role="img">
              <Icon name="success" size="sm" />
              {checklist.done}/{checklist.total}
            </span>
          )}
          {Boolean(task.comments) && (
            <span className="du-workspace-meta" role="img" aria-label={w.comments(task.comments!)}><Icon name="chat" size="sm" />{task.comments}</span>
          )}
          {Boolean(task.attachments) && (
            <span className="du-workspace-meta" role="img" aria-label={w.attachments(task.attachments!)}><Icon name="attach" size="sm" />{task.attachments}</span>
          )}
          {people && <span className="du-workspace-card-people">{people}</span>}
        </div>
      )}
      {footer && <div className="du-workspace-card-footer">{footer}</div>}
    </article>
  );
}

/** 列被锁住时放在列名旁的小锁。 */
export function LockedMark({ reason }: { reason: string }) {
  const w = useWorkspaceWords();
  return <span className="du-workspace-locked" role="img" aria-label={w.locked(reason)} title={reason}><Icon name="lock" size="sm" /></span>;
}
