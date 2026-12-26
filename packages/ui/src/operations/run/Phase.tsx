// 一次运行的处境。形状先说清楚，颜色只是加重；和会话里相同的状态，用会话里同一个记号。
import type { RootProps } from "../../foundation/utils.ts";
import type { ReactNode } from "react";
import type { RunState } from "../../conversation/types.ts";
import { glyphs } from "../../foundation/glyphs.ts";
import { useWords } from "../Settings.tsx";
import type { Phase, RunData, Tone } from "../types.ts";
import { CountdownText } from "../parts/Bits.tsx";
import { cx, Icon, StateMark, type IconName, type IconSize, Badge, GlyphDrawing, type Glyph } from "../parts/shared.ts";
import "../base.css";
import "./run.css";

const shared: Partial<Record<Phase, RunState>> = {
  queued: "queued", starting: "running", running: "running", waiting: "waiting", "needs-you": "needs-you", done: "done", failed: "failed", stopped: "stopped",
};

const own: Partial<Record<Phase, Glyph>> = {
  pausing: "M16.88 10A6.88 6.88 0 1 1 10 3.13M8 7.5v5M12 7.5v5",
  paused: glyphs.circlePause,
  limited: "M4 15a7.5 7.5 0 1 1 12 0M10 11.5l3.25-4.25M10 11.5v0.06",
  manual: "M5 3.25l11 6.13-4.88 1.38-2.38 4.5z",
  moving: "M3.25 7h11.75M12 4 15 7 12 10M16.75 13.25H5M8 10.25 5 13.25 8 16.25",
  recovering: "M16.25 10a6.25 6.25 0 1 1-1.88-4.5M16.5 3v3.38h-3.38",
  stopping: "M16.88 10A6.88 6.88 0 1 1 10 3.13M7.88 7.88h4.25v4.25H7.88z",
};

export const phaseTone: Record<Phase, Tone> = {
  queued: "neutral", starting: "accent", running: "accent", waiting: "neutral", "needs-you": "warning", pausing: "neutral", paused: "neutral", limited: "warning",
  manual: "info", moving: "info", recovering: "warning", stopping: "neutral", done: "success", failed: "danger", stopped: "neutral",
};

export interface PhaseMarkProps extends RootProps<HTMLSpanElement> {
  phase: Phase;
  size?: IconSize;
  /** 旁边没有字时，让读屏说出状态。 */
  label?: boolean;
}

export function PhaseMark({ phase, size = "md", label, className, style, ref }: PhaseMarkProps) {
  const words = useWords(), known = shared[phase], says = words.phases[phase];
  return (
    <span style={style} ref={ref} className={cx("du-operations-phase", `du-operations-phase-${phase}`, className)} data-tone={phaseTone[phase]} {...(label ? { role: "img", "aria-label": says, title: says } : { "aria-hidden": true })}>
      {known ? <StateMark state={known} size={size} /> : <GlyphDrawing glyph={own[phase]!} size={size} />}
    </span>
  );
}

/** 记号加状态的名字。 */
export function PhaseTag({ phase, className, style, ref }: { phase: Phase } & RootProps<HTMLSpanElement>) {
  const words = useWords();
  return <Badge ref={ref} className={className} style={style} tone={phaseTone[phase]} icon={<PhaseMark phase={phase} size="sm" />}>{words.phases[phase]}</Badge>;
}

const holdIcon: Record<NonNullable<RunData["hold"]>["reason"], IconName> = {
  limit: "bolt", approval: "shieldCheck", answer: "chat", dependency: "link", schedule: "clock", slot: "layers", person: "person",
};

export interface RunNoticeProps extends RootProps {
  run: Pick<RunData, "phase" | "hold" | "error">;
  /** 右边的操作。 */
  actions?: ReactNode;
}

/** 被什么拦住、出了什么错。没有要说的就什么都不画。 */
export function RunNotice({ run, actions, className, style, ref }: RunNoticeProps) {
  const words = useWords(), { hold, error } = run;
  if (!hold && !error) return null;
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-notice", className)} data-tone={error ? "danger" : phaseTone[run.phase]} role={error ? "alert" : "status"}>
      <Icon name={error ? "alert" : holdIcon[hold!.reason]} size="md" />
      <span>{error ?? hold!.text}{!error && hold!.until !== undefined && <> · <CountdownText to={hold!.until} prefix={words.goesOnIn} /></>}</span>
      {actions && <div className="du-operations-acts">{actions}</div>}
    </div>
  );
}
