// 会话细节的头部：这是什么事、谁在哪里做、做了多久、现在能对它做什么。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import type { ReactNode } from "react";
import { MeterTrack } from "../../foundation/MeterTrack.tsx";
import { isLive } from "../core/lifecycle.ts";
import { useWords } from "../Settings.tsx";
import type { Handled, RunData, RunHandlers } from "../types.ts";
import { FileChanges, Elapsed, When, Who } from "../parts/Bits.tsx";
import { Icon, InlineEdit } from "../parts/shared.ts";
import { placeIcon } from "../environment/Place.tsx";
import { RunControls } from "./RunControls.tsx";
import { PhaseTag, RunNotice } from "./Phase.tsx";
import "../base.css";
import "./run.css";

export interface RunHeaderProps extends RunHandlers, RootProps<HTMLElement> {
  run: RunData;
  /** 给了就能就地改名。 */
  onRename?: (run: string, title: string) => Handled;
  onOpenPlace?: (place: string) => void;
  onOpenChanges?: (run: string) => void;
  /** 提示条右边的操作，例如“换人做”。 */
  noticeAction?: ReactNode;
  /** 标题上方，例如返回和项目名。 */
  above?: ReactNode;
  /** 控制按钮左边，例如遥控和通知。 */
  end?: ReactNode;
}

export function RunHeader({ run, onRename, onOpenPlace, onOpenChanges, noticeAction, above, end, className, style, ref, ...on }: RunHeaderProps) {
  const words = useWords(), { place, changes, progress } = run, live = isLive(run.phase);
  const where = place && <><Icon name={placeIcon[place.kind]} size="sm" />{place.name}{run.branch && <span className="du-operations-mono">{run.branch}</span>}</>;
  return (
    <header style={style} ref={ref} className={cx("du-operations du-operations-header", className)}>
      {above && <div className="du-operations-header-above">{above}</div>}
      <div className="du-operations-header-main">
        <div className="du-operations-header-words">
          <h2>{onRename ? <InlineEdit value={run.title} label={words.rename} onCommit={async (title) => { await onRename(run.id, title); }} /> : run.title}</h2>
          <div className="du-operations-header-facts">
            <PhaseTag phase={run.phase} />
            <Who who={run.who} maker />
            {where && (onOpenPlace ? <button type="button" onClick={() => onOpenPlace(place.id)}>{where}</button> : <span>{where}</span>)}
            <span><Icon name="clock" size="sm" />{live ? <Elapsed from={run.startedAt} live /> : <><When at={run.endedAt ?? run.startedAt} />{run.endedAt !== undefined && <> · {words.took} <Elapsed from={run.startedAt} to={run.endedAt} /></>}</>}</span>
            {changes && (onOpenChanges ? <button type="button" onClick={() => onOpenChanges(run.id)}><FileChanges {...changes} /></button> : <FileChanges {...changes} />)}
            {run.spent && <span>{run.spent}</span>}
          </div>
        </div>
        <div className="du-operations-header-acts">{end}<RunControls run={run} {...on} onOpen={undefined} /></div>
      </div>
      {progress && progress.total > 0 && live && (
        <div className="du-operations-header-progress"><MeterTrack share={progress.done / progress.total} tone="accent" label={words.progress} text={words.of(progress.done, progress.total)} /><span>{run.now ?? words.of(progress.done, progress.total)}</span></div>
      )}
      <RunNotice run={run} actions={noticeAction} />
    </header>
  );
}
