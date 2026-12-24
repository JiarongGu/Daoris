import { createContext, use, type ReactNode } from "react";

/** 组件报告的事件写到页面底部，看得见每个回调何时发生、带着什么。 */
export const Report = createContext<(name: string, detail?: string) => void>(() => undefined);
export const useReport = () => use(Report);

export function Chapter({ title, note, children }: { title: string; note?: string; children: ReactNode }) {
  return <section className="du-data-demo-chapter"><header><h2>{title}</h2>{note && <p>{note}</p>}</header>{children}</section>;
}
