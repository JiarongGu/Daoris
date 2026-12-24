import { useMemo, useState, type ReactNode } from "react";
import type { Visit } from "../../core/display.ts";
import { lang, ui } from "../../core/translate.ts";
import { Anchor } from "./link.tsx";
import "./grid.css";

export interface GridColumn { title: string; align: "start" | "end" }
export interface GridRow { cells: ReactNode[]; weights: (string | number)[]; to?: string }

const page = 20;

function compare(a: string | number, b: string | number) {
  // Numbers come before words, so a column with a few blanks still sorts by its figures.
  if (typeof a === "number" && typeof b === "number") return a - b;
  if (typeof a !== typeof b) return typeof a === "number" ? -1 : 1;
  return String(a).localeCompare(String(b), lang, { numeric: true, sensitivity: "base" });
}

/// Rows under columns. A press on a column sorts by it, again turns it around, and a third time gives back the author's order. A long table
/// begins with its first page. A row that leads somewhere does so from its first cell, and from anywhere on it with the pointer.
export function Grid({ columns, rows, caption, empty, visit }: {
  columns: GridColumn[]; rows: GridRow[]; caption?: string; empty?: string; visit: Visit;
}) {
  const [order, sort] = useState<{ by: number; down: boolean }>();
  const [shown, show] = useState(page);
  const sorted = useMemo(() => {
    if (!order || order.by >= columns.length) return rows;
    const turn = order.down ? -1 : 1;
    return rows.map((row, at) => ({ row, at }))
      .sort((a, b) => turn * compare(a.row.weights[order.by] ?? "", b.row.weights[order.by] ?? "") || a.at - b.at).map(({ row }) => row);
  }, [rows, order, columns.length]);
  const left = sorted.length - shown;
  if (!rows.length) return <p className="shown-empty">{caption && <strong>{caption}</strong>}{empty ?? ui("display.empty")}</p>;
  return <div className="shown-grid">
    <div className="shown-grid-scroll" tabIndex={0} role="group" aria-label={caption}>
      <table>
        {caption && <caption>{caption}</caption>}
        <thead><tr>{columns.map(({ title, align }, i) => {
          const mine = order?.by === i;
          return <th key={i} scope="col" data-align={align} aria-sort={mine ? order.down ? "descending" : "ascending" : "none"}>
            <button type="button" onClick={() => sort(!mine ? { by: i, down: false } : order.down ? undefined : { by: i, down: true })}>
              {title}<span aria-hidden="true">{mine ? order.down ? "↓" : "↑" : ""}</span>
            </button>
          </th>;
        })}</tr></thead>
        <tbody>{sorted.slice(0, shown).map((row, r) => <tr key={r} data-leads={row.to !== undefined || undefined}
          onClick={row.to === undefined ? undefined : event => {
            // A press on something of its own, or the end of a selection, is not a press on the row.
            if ((event.target as Element).closest("a, button, summary") || getSelection()?.toString()) return;
            event.currentTarget.querySelector("a")?.click();
          }}>
          {columns.map(({ align }, i) => <td key={i} data-align={align}>
            {i === 0 && row.to !== undefined ? <Anchor look="row" to={row.to} visit={visit}>{row.cells[i]}</Anchor> : row.cells[i]}
          </td>)}
        </tr>)}</tbody>
      </table>
    </div>
    {left > 0 && <button type="button" className="shown-more" onClick={() => show(shown + Math.max(page, shown))}>
      {ui("display.more", { number: String(left) })}
    </button>}
  </div>;
}
