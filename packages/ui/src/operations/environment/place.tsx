// 在哪里干活：这台电脑的文件夹、单独的一份副本、容器、别的机器、云端。
import type { RootProps } from "../../foundation/utils.ts";
import { RadioGroup } from "../../forms/choice/Choice.tsx";
import { useMemo, useState, type ReactNode } from "react";
import { useWords } from "../settings.tsx";
import type { PlaceData, SetupStep, Tone } from "../types.ts";
import { Card, Elapsed, Problem } from "../parts/bits.tsx";
import { useAct } from "../parts/act.ts";
import { Button, Collapse, cx, Icon, IconButton, Popover, SearchField, type IconName, Badge, Spinner } from "../parts/shared.ts";
import type { Handled } from "../types.ts";
import "../base.css";
import "./environment.css";

export const placeIcon: Record<PlaceData["kind"], IconName> = { folder: "folder", worktree: "branch", container: "box", remote: "monitor", cloud: "cloud" };
const placeTone: Record<NonNullable<PlaceData["state"]>, Tone> = { ready: "success", asleep: "neutral", starting: "info", busy: "warning", offline: "neutral", failed: "danger" };

/** 一行小字里说清楚在哪里。 */
export function PlaceChip({ place, onOpen, className, style }: { place: PlaceData; onOpen?: (place: string) => void } & Pick<RootProps, "className" | "style">) {
  const words = useWords();
  const body = <><Icon name={placeIcon[place.kind]} size="sm" /><span>{place.name}</span>{place.state && place.state !== "ready" && <small>{words.place.states[place.state]}</small>}</>;
  const title = [words.place.kinds[place.kind], place.description].filter(Boolean).join(" · ");
  return onOpen
    ? <button style={style} type="button" className={cx("du-operations du-operations-place", className)} title={title} onClick={() => onOpen(place.id)}>{body}</button>
    : <span style={style} className={cx("du-operations du-operations-place", className)} title={title}>{body}</span>;
}

export interface PlaceListProps extends RootProps {
  places: readonly PlaceData[];
  value?: string;
  onChange: (place: string) => void;
  /** 这组选择的名字。 */
  label?: string;
  disabled?: boolean;
}

/** 逐个列出来选。选不了的也留在原处，写明为什么。 */
export function PlaceList({ places, value, onChange, label, disabled, className, style, ref }: PlaceListProps) {
  const words = useWords(), [query, setQuery] = useState("");
  const terms = query.trim().toLowerCase();
  const shown = useMemo(() => places.filter((place) => !terms || [place.name, place.description, words.place.kinds[place.kind], ...(place.facts ?? [])].join(" ").toLowerCase().includes(terms)), [places, terms, words]);
  return (
    <div ref={ref} className={cx("du-operations du-operations-stack", className)} style={{ gap: "var(--du-space-2)", ...style }}>
      {places.length > 6 && <SearchField size="sm" label={words.place.find} value={query} onChange={setQuery} />}
      <RadioGroup layout="cards" size="sm" columns={1} aria-label={label ?? words.place.choose} value={value ?? null} disabled={disabled} onChange={onChange} options={shown.map((place) => ({
        value: place.id, icon: placeIcon[place.kind], disabledReason: place.blocked, note: place.recommended ? words.recommended : undefined,
        label: <>{place.name}{place.state && place.state !== "ready" && <Badge size="sm" tone={placeTone[place.state]}>{words.place.states[place.state]}</Badge>}</>,
        description: <>{place.error ?? place.description ?? words.place.about[place.kind]}{!!place.facts?.length && <><br />{place.facts.join(" · ")}</>}</>,
      }))} />
      {!shown.length && <p className="du-operations-quiet">{words.noMatch(query.trim())}</p>}
    </div>
  );
}

export interface RunPlacePickerProps extends Omit<PlaceListProps, "onChange"> {
  onChange: (place: string) => Handled;
  /** 列表下面的入口，例如“添加一台机器”。 */
  footer?: ReactNode;
}

/** 收成一个按钮，按下去再选。选中的地方还没准备好时，按钮上也看得见。 */
export function RunPlacePicker({ places, value, onChange, label, disabled, footer }: RunPlacePickerProps) {
  const words = useWords(), act = useAct(), [open, setOpen] = useState(false), place = places.find((one) => one.id === value);
  return (
    <Popover open={open} onOpenChange={(next: boolean) => { act.clear(); setOpen(next); }} title={label ?? words.place.choose} trigger={
      <Button size="sm" icon={place ? placeIcon[place.kind] : "folder"} end="chevronDown" busy={!!act.busy} disabled={disabled}>{place?.name ?? words.place.none}</Button>}>
      <div className="du-operations du-operations-picker">
        <PlaceList places={places} value={value} label={label} disabled={!!act.busy} onChange={(id) => act.run("place", () => onChange(id), () => setOpen(false))} />
        <Problem>{act.error}</Problem>
        {footer}
      </div>
    </Popover>
  );
}

export interface SetupProgressProps extends RootProps<HTMLElement> {
  steps: readonly SetupStep[];
  title?: string;
  /** 从第一个没成的步骤接着来。 */
  onRetry?: () => Handled;
  /** 跳过没成的这一步。 */
  onSkip?: (step: string) => Handled;
  onCancel?: () => Handled;
}

/** 准备环境的过程。正在做的和没成的自己展开输出，做完的收起。 */
export function SetupProgress({ steps, title, onRetry, onSkip, onCancel, className, style, ref }: SetupProgressProps) {
  const words = useWords(), w = words.setup, act = useAct();
  const [flipped, setFlipped] = useState<Record<string, boolean>>({});
  const failed = steps.find((step) => step.state === "failed"), running = steps.some((step) => step.state === "running"), done = steps.filter((step) => step.state === "done" || step.state === "skipped").length;
  const all = done === steps.length;
  return (
    <Card className={className} style={style} ref={ref} title={title ?? w.title} icon={failed ? "alert" : all ? "success" : "sliders"} tone={failed ? "danger" : "neutral"} description={failed ? w.stuck(failed.title) : all ? w.ready : words.of(done, steps.length)}
      actions={running && onCancel && <Button size="sm" variant="ghost" busy={act.busy === "cancel"} onClick={() => act.run("cancel", onCancel)}>{words.cancel}</Button>}>
      <ol className="du-operations-steps">
        {steps.map((step) => {
          const open = flipped[step.id] ?? (step.state === "running" || step.state === "failed"), has = !!step.output?.length;
          return (
            <li key={step.id} data-state={step.state}>
              <span className="du-operations-steps-mark" role="img" aria-label={w.states[step.state]}>
                {step.state === "done" ? <Icon name="check" size="sm" /> : step.state === "failed" ? <Icon name="close" size="sm" /> : step.state === "skipped" ? <Icon name="minus" size="sm" /> : step.state === "running" ? <Spinner size="sm" /> : <i />}
              </span>
              <div>
                <div className="du-operations-steps-line">
                  <span>{step.title}</span>{step.description && <small>{step.description}</small>}
                  <small><Elapsed from={step.startedAt} to={step.endedAt} live={step.state === "running"} /></small>
                  {has && <IconButton size="xs" icon="chevronDown" className={cx(open && "du-operations-flip")} label={open ? words.hideOutput : words.showOutput} aria-expanded={open} onClick={() => setFlipped({ ...flipped, [step.id]: !open })} />}
                </div>
                {has && <Collapse open={open}><pre className="du-operations-output" tabIndex={0}>{step.output!.join("\n")}</pre></Collapse>}
                {step.state === "failed" && (onRetry || onSkip) && (
                  <div className="du-operations-acts">
                    {onRetry && <Button size="sm" variant="solid" icon="refresh" busy={act.busy === "retry"} disabled={act.busy === "skip"} onClick={() => act.run("retry", onRetry)}>{w.retry}</Button>}
                    {onSkip && <Button size="sm" busy={act.busy === "skip"} disabled={act.busy === "retry"} onClick={() => act.run("skip", () => onSkip(step.id))}>{w.skip}</Button>}
                  </div>
                )}
              </div>
            </li>
          );
        })}
      </ol>
      <Problem onClose={act.clear}>{act.error}</Problem>
    </Card>
  );
}
