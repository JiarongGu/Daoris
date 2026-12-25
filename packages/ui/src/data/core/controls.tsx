import { useId, type ReactNode } from "react";
import "../styles/base.css";

/* 数据组件内部的小控件，不对外导出。按钮直接用地基的。 */

/** 一行小字段：名字在前，输入在后。 */
export function MiniField({ label, children }: { label: ReactNode; children: (id: string) => ReactNode }) {
  const id = useId();
  return <div className="du-data-mini"><label htmlFor={id}>{label}</label>{children(id)}</div>;
}

/** 只给朗读软件听的一句话。 */
export function Say({ children, assertive }: { children: ReactNode; assertive?: boolean }) {
  return <span className="du-foundation-hidden" role={assertive ? "alert" : "status"}>{children}</span>;
}
