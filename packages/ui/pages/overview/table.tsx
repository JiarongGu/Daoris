import { Fragment, useLayoutEffect, type ReactNode } from "react";
import { forceStates } from "./force.ts";
import "./overview.css";

export interface Column { name: string; /** 这一列停在 hover、active 还是 focus。 */ force?: string }

/** 平常、悬停、按下、有焦点，总页里每张表的头四列。 */
export const resting: Column[] = [{ name: "平常" }, { name: "悬停", force: "hover" }, { name: "按下", force: "hover active" }, { name: "焦点", force: "focus" }];

/** 横着是状态，竖着是种类。同一列里的东西该一样高、一样的底色和描边，哪里不齐一眼看得出。 */
export function Table({ title, columns, rows }: { title: string; columns: readonly Column[]; rows: readonly (readonly [name: string, ...cells: ReactNode[]])[] }) {
  useLayoutEffect(forceStates);
  return (
    <section className="du-overview-table">
      <h2>{title}</h2>
      <div style={{ gridTemplateColumns: `128px repeat(${columns.length}, minmax(max-content, 1fr))` }}>
        <span />{columns.map(({ name }) => <b key={name}>{name}</b>)}
        {rows.map(([name, ...cells]) => (
          <Fragment key={name}>
            <b>{name}</b>
            {columns.map((column, at) => <span key={column.name} data-force={column.force}>{cells[at]}</span>)}
          </Fragment>
        ))}
      </div>
    </section>
  );
}

/** 不分状态、只并排放着看的一行行。 */
export function Lines({ title, rows }: { title: string; rows: readonly (readonly [name: string, content: ReactNode])[] }) {
  useLayoutEffect(forceStates);
  return (
    <section className="du-overview-table">
      <h2>{title}</h2>
      {rows.map(([name, content]) => <div key={name} className="du-overview-line"><b>{name}</b><div>{content}</div></div>)}
    </section>
  );
}
