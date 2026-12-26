import type { ReactNode } from "react";
import { CopyButton } from "../../foundation/button.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { useDataWords } from "../core/words.tsx";
import "../styles/base.css";
import "../styles/panel.css";

export interface Fact {
  key: string;
  label: ReactNode;
  value: ReactNode;
  /** 给了就能复制，内容是它而不是显示的写法。 */
  copy?: string;
  /** 路径、编号这类用等宽字。 */
  mono?: boolean;
  /** 占满整行。 */
  wide?: boolean;
}

export interface FactsProps extends RootProps<HTMLDListElement> { facts: readonly Fact[]; /** 一行放几对，窄了自动变一列。 */ columns?: 1 | 2 | 3; layout?: "side" | "stack"; }

/** 一条记录的各个字段。空的写“未填写”，不留白让人猜。 */
export function Facts({ facts, columns = 1, layout = "side", className, style, ref }: FactsProps) {
  const w = useDataWords();
  return <dl style={style} ref={ref} className={cx("du-data-facts", className)} data-layout={layout} data-columns={columns}>{facts.map((fact) => {
    const none = fact.value === null || fact.value === undefined || fact.value === "";
    return <div key={fact.key} data-wide={fact.wide || undefined}><dt>{fact.label}</dt><dd data-mono={fact.mono || undefined} data-none={none || undefined}><span>{none ? w.notSet : fact.value}</span>{fact.copy !== undefined && <CopyButton size="xs" value={fact.copy} />}</dd></div>;
  })}</dl>;
}
