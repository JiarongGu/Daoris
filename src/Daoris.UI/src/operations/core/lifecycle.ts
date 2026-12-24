// 一次运行能走到哪里。界面、宿主和示例共用这一张表，按钮就不会和真实状态说两样话。
import type { Phase, PhaseGroup, RunAct, RunData } from "../types.ts";

interface Trait {
  group: PhaseGroup;
  /** 时间还在走。 */
  live: boolean;
  acts: readonly RunAct[];
}

const busy: readonly RunAct[] = ["pause", "take-over", "switch", "move", "stop"];

const traits: Record<Phase, Trait> = {
  "needs-you": { group: "attention", live: false, acts: ["take-over", "switch", "move", "stop"] },
  failed: { group: "attention", live: false, acts: ["retry", "take-over", "switch", "archive"] },
  manual: { group: "attention", live: true, acts: ["give-back", "stop"] },
  running: { group: "active", live: true, acts: busy },
  waiting: { group: "active", live: true, acts: busy },
  starting: { group: "active", live: true, acts: ["stop"] },
  pausing: { group: "active", live: true, acts: ["resume", "stop"] },
  moving: { group: "active", live: true, acts: [] },
  recovering: { group: "active", live: true, acts: ["pause", "take-over", "stop"] },
  stopping: { group: "active", live: true, acts: [] },
  queued: { group: "held", live: false, acts: ["start", "move", "stop"] },
  paused: { group: "held", live: false, acts: ["resume", "take-over", "switch", "move", "stop"] },
  limited: { group: "held", live: false, acts: ["switch", "move", "stop"] },
  done: { group: "finished", live: false, acts: ["archive"] },
  stopped: { group: "finished", live: false, acts: ["retry", "archive"] },
};

export const phaseGroups: readonly PhaseGroup[] = ["attention", "active", "held", "finished"];

export const groupOf = (phase: Phase): PhaseGroup => traits[phase].group;
export const isLive = (phase: Phase): boolean => traits[phase].live;
export const isSettled = (phase: Phase): boolean => phase === "done" || phase === "failed" || phase === "stopped";
export const actsOf = (phase: Phase): readonly RunAct[] => traits[phase].acts;
export const canAct = (phase: Phase, act: RunAct): boolean => traits[phase].acts.includes(act);

/**
 * 按下之后先变成什么样子。做不了的事返回 undefined。
 * 真正的结果仍由宿主说了算，这里只给出立刻能看到的下一步。
 */
export function phaseAfter(phase: Phase, act: RunAct, when: "step" | "now" = "step"): Phase | undefined {
  if (!canAct(phase, act)) return undefined;
  switch (act) {
    case "start": case "retry": return "starting";
    case "pause": return when === "now" ? "paused" : "pausing";
    case "resume": case "give-back": return "running";
    case "stop": return traits[phase].live ? "stopping" : "stopped";
    case "take-over": return "manual";
    case "move": return "moving";
    case "switch": return phase;
    case "archive": return phase;
  }
}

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
