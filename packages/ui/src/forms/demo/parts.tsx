import { createContext, useContext } from "react";
import type { ReactNode } from "react";
import type { ChangeMeta } from "../index.ts";

/** 示例页面记录事件用的：名字、来由、内容 */
export type Say = (name: string, value: unknown, meta?: ChangeMeta) => void;
const Log = createContext<Say>(() => undefined);
export const LogProvider = Log.Provider;
export const useSay = () => useContext(Log);

export function Block({ title, about, wide, children }: { title: string; about?: string; wide?: boolean; children: ReactNode }) {
  return (
    <section className={wide ? "du-forms-demo-block is-wide" : "du-forms-demo-block"}>
      <header>
        <h3>{title}</h3>
        {about ? <p>{about}</p> : null}
      </header>
      <div className="du-forms-demo-body">{children}</div>
    </section>
  );
}
