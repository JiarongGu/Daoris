import { useCallback } from "react";
import { useWords } from "../settings.tsx";
import type { Handled } from "../types.ts";
import { useActing } from "./shared.ts";

export interface Acting {
  /** 正在进行的是哪一件，用按下时给的名字认。 */
  busy: string | undefined;
  /** 上一次没办成的原因。 */
  problem: string | undefined;
  /** 没办成的是哪一件。 */
  from: string | undefined;
  /** 做一件事。完成之前不接受第二件；done 只在办成并且还在页面上时执行。 */
  run: (key: string, act: () => Handled, done?: () => void) => void;
  clear: () => void;
}

/** 按下、等结果、说清楚失败。run 不把等待交出去：对话框见到有人在等，会等完再自己关一次。 */
export function useAct(): Acting {
  const { busy, problem, from, run: start, clear } = useActing(useWords().failed);
  const run = useCallback((key: string, act: () => Handled, done?: () => void) => { void start(key, act, done); }, [start]);
  return { busy, problem, from, run, clear };
}
