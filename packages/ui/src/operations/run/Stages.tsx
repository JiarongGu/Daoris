// 这件事分几段走到哪里，以及能退回去的地方。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useState } from "react";
import { useWords } from "../Settings.tsx";
import type { Checkpoint, Handled, RewindScope, Stage } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Card, FileChanges, Elapsed, Problem, When } from "../parts/Bits.tsx";
import { Button, DialogClose, Dialog, Icon, IconButton, ParticipantMark, RadioGroup, Empty } from "../parts/shared.ts";
import "../base.css";
import "./run.css";

export interface StageTrackProps extends RootProps {
  stages: readonly Stage[];
  label?: string;
  /** 正在看的那一段。 */
  current?: string;
  onOpen?: (stage: string) => void;
}

/** 横着排开，窄了自动竖过来。 */
export function StageTrack({ stages, label, current, onOpen, className, style, ref }: StageTrackProps) {
  const words = useWords();
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-stages-box", className)}>
      <ol className="du-operations-stages" aria-label={label ?? words.stages}>
        {stages.map((stage, at) => {
          const body = (
            <>
              <span className="du-operations-stage-mark" aria-hidden="true">
                {stage.state === "done" ? <Icon name="check" size="xs" /> : stage.state === "failed" ? <Icon name="close" size="xs" /> : stage.state === "blocked" ? <Icon name="lock" size="xs" /> : stage.state === "skipped" ? <Icon name="minus" size="xs" /> : at + 1}
              </span>
              <span className="du-operations-stage-words">
                <span>{stage.title}<span className="du-foundation-hidden">{words.stageStates[stage.state]}</span></span>
                <small>{stage.who && <ParticipantMark who={stage.who} size="xs" />}{stage.description ?? stage.who?.name ?? words.stageStates[stage.state]}{stage.startedAt !== undefined && <> · <Elapsed from={stage.startedAt} to={stage.endedAt} live={stage.state === "now"} /></>}</small>
              </span>
            </>
          );
          return (
            <li key={stage.id} data-state={stage.state} data-current={stage.id === current || undefined} aria-current={stage.state === "now" ? "step" : undefined}>
              {onOpen ? <button type="button" onClick={() => onOpen(stage.id)}>{body}</button> : <div>{body}</div>}
            </li>
          );
        })}
      </ol>
    </div>
  );
}

export interface CheckpointListProps extends RootProps<HTMLElement> {
  checkpoints: readonly Checkpoint[];
  /** 现在停在哪一个之后。 */
  current?: string;
  onRewind?: (checkpoint: string, scope: RewindScope) => Handled;
  /** 看这之后改了什么。 */
  onCompare?: (checkpoint: string) => void;
  onKeep?: (checkpoint: string, kept: boolean) => Handled;
}

/** 走过的每一步都能退回去。退之前说清楚哪些会变、哪些不会。 */
export function CheckpointList({ checkpoints, current, onRewind, onCompare, onKeep, className, style, ref }: CheckpointListProps) {
  const words = useWords(), w = words.rewind, act = useAct();
  const [asked, setAsked] = useState<Checkpoint>(), [open, setOpen] = useState(false), [scope, setScope] = useState<RewindScope>("both");
  const ask = (point: Checkpoint) => { act.clear(); setScope("both"); setAsked(point); setOpen(true); };
  return (
    <Card className={className} style={style} ref={ref} title={w.title} description={w.note} icon="history" flush>
      {!checkpoints.length ? <Empty art={<Icon name="history" size="xl" />} title={w.none} description={w.noneDetail} /> : (
        <ol className="du-operations-points">
          {checkpoints.map((point) => (
            <li key={point.id} data-current={point.id === current || undefined}>
              <i aria-hidden="true" />
              <div>
                <span className="du-operations-points-title">{point.title}{point.kept && <Icon name="bookmark" size="sm" label={w.kept} />}</span>
                <small><When at={point.at} />{point.changes && <FileChanges {...point.changes} />}{point.locked && <span>{point.locked}</span>}</small>
              </div>
              <div className="du-operations-points-acts">
                {onKeep && <IconButton size="sm" icon="bookmark" label={point.kept ? w.unkeep : w.keep} pressed={!!point.kept} action={() => onKeep(point.id, !point.kept)} />}
                {onCompare && <IconButton size="sm" icon="diff" label={w.compare} onClick={() => onCompare(point.id)} />}
                {onRewind && (point.id === current ? <span className="du-operations-quiet">{w.here}</span> : <Button size="sm" icon="undo" disabledReason={point.locked} onClick={() => ask(point)}>{w.go}</Button>)}
              </div>
            </li>
          ))}
        </ol>
      )}
      {onRewind && (
        <Dialog open={open} onOpenChange={setOpen} width="sm" title={asked && w.ask(asked.title)} description={w.askDetail} busy={!!act.busy}
          onSubmit={() => { if (asked) act.run("rewind", () => onRewind(asked.id, scope), () => setOpen(false)); }}
          footer={<><DialogClose><Button disabled={!!act.busy}>{words.cancel}</Button></DialogClose><Button type="submit" variant="solid" busy={!!act.busy} data-du-nav-start="">{w.go}</Button></>}>
          <div className="du-operations du-operations-stack">
            <RadioGroup<RewindScope> aria-label={w.scope} layout="cards" value={scope} onChange={setScope} options={(["both", "files", "talk"] as const).map((value) => ({ value, label: w.scopes[value], description: w.scopeDetails[value] }))} />
            {asked?.changes && scope !== "talk" && <p className="du-operations-line du-operations-quiet">{w.undoes}<FileChanges {...asked.changes} /></p>}
            <Problem>{act.error}</Problem>
          </div>
        </Dialog>
      )}
    </Card>
  );
}
