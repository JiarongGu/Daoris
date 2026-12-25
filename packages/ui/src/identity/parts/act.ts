import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { isThenable, reasonOf } from "../../foundation/utils.ts";
import { useAccessWords } from "../settings.tsx";
import type { Report } from "../core/types.ts";

export interface Reporting<E> {
  /** 交出一件事。key 认的是哪一行或哪个按钮，同一个 key 没完之前不接受第二次。done 只在办成并且还在页面上时执行。 */
  send: (event: E, key: string, done?: () => void) => void;
  busy: (key: string) => boolean;
  /** 上一次没办成的原因。 */
  problem: (key: string) => string | undefined;
  clear: (key: string) => void;
}

/** 按下、等宿主、说清楚失败。每一行各等各的，一行没完不耽误别的行。 */
export function useReport<E>(onEvent: Report<E> | undefined): Reporting<E> {
  const { failed } = useAccessWords();
  const [marks, setMarks] = useState<Readonly<Record<string, { problem?: string } | undefined>>>({});
  const alive = useRef(false), going = useRef(new Set<string>()), report = useRef(onEvent);
  useEffect(() => { report.current = onEvent; });
  useEffect(() => { alive.current = true; return () => { alive.current = false; }; }, []);
  const mark = useCallback((key: string, value: { problem?: string } | undefined) => {
    if (alive.current) setMarks((was) => (was[key] === undefined && value === undefined ? was : { ...was, [key]: value }));
  }, []);
  const send = useCallback((event: E, key: string, done?: () => void) => {
    if (going.current.has(key)) return;
    const finish = () => { going.current.delete(key); mark(key, undefined); if (alive.current) done?.(); };
    const fail = (error: unknown) => { going.current.delete(key); mark(key, { problem: reasonOf(error, failed) }); };
    try {
      const answer = report.current?.(event);
      if (!isThenable(answer)) return finish();
      going.current.add(key);
      mark(key, {});
      answer.then(finish, fail);
    } catch (error) {
      fail(error);
    }
  }, [failed, mark]);
  return useMemo(() => ({
    send, clear: (key) => mark(key, undefined),
    busy: (key) => marks[key] !== undefined && marks[key].problem === undefined,
    problem: (key) => marks[key]?.problem,
  }), [send, mark, marks]);
}
