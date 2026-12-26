// 把正在做的事搬到别处接着做。先选去哪里，再逐项看能不能搬，搬的过程看得见，没搬成就还在原处。
import { useEffect, useState } from "react";
import { useWords } from "../Settings.tsx";
import type { Handled, MoveCheck, PlaceData, RunData, SetupStep } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Problem } from "../parts/Bits.tsx";
import { Button, Checkbox, Dialog, DialogClose, Icon, type IconName, useLatest, Spinner } from "../parts/shared.ts";
import { PlaceChip, PlaceList } from "./Place.tsx";
import "../base.css";
import "./environment.css";

export interface MoveRequest {
  place: string;
  /** 搬完之后马上接着做。 */
  goOn: boolean;
}

export interface MoveDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  run: Pick<RunData, "id" | "title" | "place">;
  places: readonly PlaceData[];
  /** 选了一个去处。宿主从这里开始检查，结果放进 checks。 */
  onPlace?: (place: string) => void;
  /** 对当前选中的去处检查出来的事。 */
  checks?: readonly MoveCheck[];
  /** 当场解决一项，例如先存下没提交的改动。 */
  onFix?: (check: string, place: string) => Handled;
  /** 一起搬过去的东西，和留在原处的东西。 */
  goes?: readonly string[];
  stays?: readonly string[];
  /** 返回的 Promise 有结果，才算搬完。 */
  onMove: (request: MoveRequest) => Handled;
  /** 搬的过程。给了就在进行时显示。 */
  steps?: readonly SetupStep[];
  /** 搬完之后去看它。 */
  onOpenMoved?: (place: string) => void;
}

const checkIcon: Record<MoveCheck["state"], IconName> = { ok: "check", note: "info", stop: "alert", checking: "clock" };

export function MoveDialog({ open, onOpenChange, run, places, onPlace, checks = [], onFix, goes, stays, onMove, steps, onOpenMoved }: MoveDialogProps) {
  const words = useWords(), w = words.move, act = useAct(), others = places.filter((place) => place.id !== run.place?.id);
  const [place, setPlace] = useState<string>(), [goOn, setGoOn] = useState(true), [moved, setMoved] = useState(false);
  // 搬完之后 run.place 就是新地方了，所以打开时就记下从哪里来。
  const [from, setFrom] = useState(run.place);
  const clear = act.clear, tell = useLatest(onPlace);
  const start = others.find((one) => one.recommended && !one.blocked)?.id ?? others.find((one) => !one.blocked)?.id;
  // 每次打开都从推荐的去处重新开始。
  useEffect(() => {
    if (!open) return;
    setMoved(false); setGoOn(true); setPlace(start); setFrom(run.place); clear();
    if (start) tell(start);
    // 打开之后名单变了，不改动人已经选好的。
  }, [open]);
  const target = places.find((one) => one.id === place), moving = act.busy === "move";
  const stopped = checks.filter((check) => check.state === "stop").length, checking = checks.some((check) => check.state === "checking");
  const why = !target ? w.needPlace : checking ? w.checking : stopped ? w.blocked(stopped) : undefined;

  return (
    <Dialog open={open} onOpenChange={onOpenChange} width="md" busy={moving} title={moved ? w.done(target?.name ?? "") : w.title} description={moved ? (goOn ? w.doneGoing : w.doneWaiting) : run.title}
      footer={moved
        ? <><DialogClose><Button>{words.close}</Button></DialogClose>{onOpenMoved && place && <Button variant="solid" onClick={() => { onOpenChange(false); onOpenMoved(place); }}>{w.look}</Button>}</>
        : <><DialogClose><Button disabled={moving}>{words.cancel}</Button></DialogClose>
          <Button variant="solid" busy={moving} busyLabel={w.moving} disabledReason={why} onClick={() => place && act.run("move", () => onMove({ place, goOn }), () => setMoved(true))}>{w.go}</Button></>}>
      <div className="du-operations du-operations-stack">
        <div className="du-operations-way">
          {from ? <PlaceChip place={from} /> : <span className="du-operations-quiet">{words.place.none}</span>}
          <Icon name="arrowRight" size="md" label={w.to} />
          {target ? <PlaceChip place={target} /> : <span className="du-operations-quiet">{w.where}</span>}
        </div>
        {moved ? null : moving ? (
          <ol className="du-operations-steps" aria-live="polite">
            {(steps?.length ? steps : [{ id: "move", title: w.moving, state: "running" as const }]).map((step) => (
              <li key={step.id} data-state={step.state}>
                <span className="du-operations-steps-mark" role="img" aria-label={words.setup.states[step.state]}>{step.state === "done" ? <Icon name="check" size="sm" /> : step.state === "failed" ? <Icon name="close" size="sm" /> : step.state === "running" ? <Spinner size="sm" /> : <i />}</span>
                <div className="du-operations-steps-line"><span>{step.title}</span>{step.description && <small>{step.description}</small>}</div>
              </li>
            ))}
          </ol>
        ) : <>
          <PlaceList places={others} value={place} label={w.where} disabled={!!act.busy} onChange={(id) => { act.clear(); setPlace(id); onPlace?.(id); }} />
          {checks.length > 0 && target && (
            <div className="du-operations-checks">
              <h4>{w.checks}</h4>
              <ul aria-live="polite" aria-busy={checking}>
                {checks.map((check) => (
                  <li key={check.id} data-tone={check.state === "stop" ? "danger" : check.state === "note" ? "warning" : check.state === "ok" ? "success" : "neutral"}>
                    <Icon name={checkIcon[check.state]} size="md" label={w.checkStates[check.state]} />
                    <span><span>{check.title}</span>{check.description && <small>{check.description}</small>}</span>
                    {check.fix && onFix && (check.state === "stop" || check.state === "note") && <Button size="sm" busy={act.busy === check.id} disabled={!!act.busy && act.busy !== check.id} onClick={() => act.run(check.id, () => onFix(check.id, target.id))}>{check.fix}</Button>}
                  </li>
                ))}
              </ul>
            </div>
          )}
          {(goes?.length || stays?.length) ? (
            <dl className="du-operations-sides">
              {!!goes?.length && <div><dt>{w.goes}</dt>{goes.map((one) => <dd key={one}>{one}</dd>)}</div>}
              {!!stays?.length && <div><dt>{w.stays}</dt>{stays.map((one) => <dd key={one}>{one}</dd>)}</div>}
            </dl>
          ) : null}
          <Checkbox checked={goOn} onChange={setGoOn} label={w.goOn} description={w.goOnDetail} />
        </>}
        <Problem>{act.error && (act.from === "move" ? w.still(act.error) : act.error)}</Problem>
      </div>
    </Dialog>
  );
}
