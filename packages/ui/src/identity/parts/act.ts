import { useCallback, useEffect, useRef, useState } from "react";
import { isThenable, reasonOf } from "../../foundation/utils.ts";
import { useAccessWords } from "../Settings.tsx";

/** 一个回调收哪些值。 */
export type HandlerArgs<F> = NonNullable<F> extends (...args: infer A) => unknown ? A : never;

type Named<A extends string> = A extends `${infer X}-${infer Y}` ? `${Capitalize<X>}${Named<Y>}` : Capitalize<A>;
/** 数据的 `can` 里写 sign-in，回调就叫 onSignIn。 */
export const handlerOf = <A extends string>(act: A) => `on${act.replace(/(?:^|-)(.)/g, (_, letter: string) => letter.toUpperCase())}` as `on${Named<A>}`;

export interface Reporting<H> {
  /** 宿主收不收这件事。不收的就不画。 */
  takes: (name: keyof H) => boolean;
  /** 交出一件事。key 认的是哪一行或哪个按钮，同一个 key 没完之前不接受第二次。done 只在办成并且还在页面上时执行。 */
  send: <K extends keyof H>(name: K, args: HandlerArgs<H[K]>, key: string, done?: () => void) => void;
  busy: (key: string) => boolean;
  /** 上一次没办成的原因。 */
  error: (key: string) => string | undefined;
  clear: (key: string) => void;
}

/** 按下、等宿主、说清楚失败。每一行各等各的，一行没完不耽误别的行。 */
export function useReport<H extends object>(handlers: H): Reporting<H> {
  const { failed } = useAccessWords();
  const [marks, setMarks] = useState<Readonly<Record<string, { error?: string } | undefined>>>({});
  const alive = useRef(false), going = useRef(new Set<string>()), report = useRef(handlers);
  useEffect(() => { report.current = handlers; });
  useEffect(() => { alive.current = true; return () => { alive.current = false; }; }, []);
  const mark = useCallback((key: string, value: { error?: string } | undefined) => {
    if (alive.current) setMarks((was) => (was[key] === undefined && value === undefined ? was : { ...was, [key]: value }));
  }, []);
  const send = useCallback<Reporting<H>["send"]>((name, args, key, done) => {
    if (going.current.has(key)) return;
    const finish = () => { going.current.delete(key); mark(key, undefined); if (alive.current) done?.(); };
    const fail = (error: unknown) => { going.current.delete(key); mark(key, { error: reasonOf(error, failed) }); };
    try {
      const answer = (report.current[name] as ((...given: unknown[]) => unknown) | undefined)?.(...args);
      if (!isThenable(answer)) return finish();
      going.current.add(key);
      mark(key, {});
      answer.then(finish, fail);
    } catch (error) {
      fail(error);
    }
  }, [failed, mark]);
  return {
    send, takes: (name) => typeof handlers[name] === "function", clear: (key) => mark(key, undefined),
    busy: (key) => marks[key] !== undefined && marks[key].error === undefined,
    error: (key) => marks[key]?.error,
  };
}
