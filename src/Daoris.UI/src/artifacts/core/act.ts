import { useCallback } from "react";
import { useActing } from "../../foundation/act.ts";
import { useArtifactWords } from "../words.tsx";
import { useLatest } from "./foundation.ts";

export interface Act<A extends unknown[]> {
  busy: boolean;
  /** 上一次没成的原因，一句话。 */
  problem: string | undefined;
  /** 做成了返回 true。正在做时再按不会重复做。 */
  run: (...args: A) => Promise<boolean>;
  clear: () => void;
}

/** 一件可能要等、可能不成的事：等的时候不接受第二次，不成就把原因留在原处。 */
export function useAct<A extends unknown[]>(work: ((...args: A) => unknown) | undefined): Act<A> {
  const words = useArtifactWords();
  const { busy, problem, run: act, clear } = useActing(words.common.failed);
  const latest = useLatest(work);
  const run = useCallback((...args: A) => act("act", () => latest(...args)), [act, latest]);
  return { busy: busy !== undefined, problem, run, clear };
}
