// 每种处境归哪一组、时间还走不走。
import type { Phase, PhaseGroup, RunData } from "../types.ts";

interface Trait {
  group: PhaseGroup;
  /** 时间还在走。 */
  live: boolean;
}

const traits: Record<Phase, Trait> = {
  "needs-you": { group: "attention", live: false },
  failed: { group: "attention", live: false },
  manual: { group: "attention", live: true },
  running: { group: "active", live: true },
  waiting: { group: "active", live: true },
  starting: { group: "active", live: true },
  pausing: { group: "active", live: true },
  moving: { group: "active", live: true },
  recovering: { group: "active", live: true },
  stopping: { group: "active", live: true },
  queued: { group: "held", live: false },
  paused: { group: "held", live: false },
  limited: { group: "held", live: false },
  done: { group: "finished", live: false },
  stopped: { group: "finished", live: false },
};

export const phaseGroups: readonly PhaseGroup[] = ["attention", "active", "held", "finished"];

export const groupOf = (phase: Phase): PhaseGroup => traits[phase].group;
export const isLive = (phase: Phase): boolean => traits[phase].live;
export const isSettled = (phase: Phase): boolean => phase === "done" || phase === "failed" || phase === "stopped";

/** 按处境分好组，空组不出现。组内保持原来的次序。 */
export function groupRuns<T extends Pick<RunData, "phase">>(runs: readonly T[]): { group: PhaseGroup; runs: T[] }[] {
  return phaseGroups
    .map((group) => ({ group, runs: runs.filter((run) => groupOf(run.phase) === group) }))
    .filter((part) => part.runs.length > 0);
}

export function countPhases(runs: readonly Pick<RunData, "phase">[]): Record<PhaseGroup, number> {
  const counts: Record<PhaseGroup, number> = { attention: 0, active: 0, held: 0, finished: 0 };
  for (const run of runs) counts[groupOf(run.phase)] += 1;
  return counts;
}
