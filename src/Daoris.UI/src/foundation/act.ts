import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useLatestRef } from "./hooks.ts";
import { isThenable, reasonOf } from "./utils.ts";

export interface Acting {
  /** 正在做的是哪一件，用开始时给的名字认；没有就是空着。 */
  busy: string | undefined;
  /** 上一次没做成的原因，一句话。下一次开始时清掉。 */
  problem: string | undefined;
  /** problem 是哪一件留下的。 */
  from: string | undefined;
  /**
   * 做一件可能要等、可能不成的事，返回做成没有，不向外抛。做完之前不接受第二件。
   * done 只在做成了、而且还在页面上时执行。
   */
  run: (key: string, work: () => unknown, done?: () => void) => Promise<boolean>;
  clear: () => void;
}

/** 按下、等结果、把失败说清楚。会交给宿主去做的操作都走这里；failed 是对方没给原因时说的话。 */
export function useActing(failed: string): Acting {
  const [state, setState] = useState<{ busy?: string; problem?: string; from?: string }>({});
  const going = useRef(false);
  const alive = useRef(false);
  const fallback = useLatestRef(failed);
  useEffect(() => { alive.current = true; return () => { alive.current = false; }; }, []);

  const run = useCallback((key: string, work: () => unknown, done?: () => void): Promise<boolean> => {
    if (going.current) return Promise.resolve(false);
    const succeed = () => {
      going.current = false;
      if (alive.current) { setState({}); done?.(); }
      return true;
    };
    const fail = (error: unknown) => {
      going.current = false;
      if (alive.current) setState({ problem: reasonOf(error, fallback.current), from: key });
      return false;
    };
    going.current = true;
    let answer: unknown;
    try { answer = work(); } catch (error) { return Promise.resolve(fail(error)); }
    // 当场做完的不闪一下“正在做”。
    if (!isThenable(answer)) return Promise.resolve(succeed());
    setState({ busy: key });
    return Promise.resolve(answer).then(succeed, fail);
  }, [fallback]);
  const clear = useCallback(() => setState((was) => (was.problem === undefined ? was : {})), []);

  const { busy, problem, from } = state;
  return useMemo(() => ({ busy, problem, from, run, clear }), [busy, problem, from, run, clear]);
}
