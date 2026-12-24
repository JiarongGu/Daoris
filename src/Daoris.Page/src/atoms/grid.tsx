import { useState, type ReactNode } from "react";
import type { Align } from "@daoris/documents";
import { ui } from "../core/translate.ts";
import { Button } from "./button.tsx";
import "./grid.css";

const step = 200;

/// A table to read. Its first row stays in sight, and a long one shows more of itself on request.
export function Grid({ label, head, rows, sides = [] }: { label: string; head: ReactNode[]; rows: ReactNode[][]; sides?: (Align | undefined)[] }) {
  const [shown, show] = useState(step);
  const wide = Math.max(head.length, ...rows.slice(0, shown).map(row => row.length));
  const columns = Array.from({ length: wide }, (_, i) => i);
  return <>
    <div className="grid" role="region" aria-label={label} tabIndex={0}><table>
      <thead><tr>{columns.map(i => <th key={i} scope="col" data-align={sides[i]}>{head[i]}</th>)}</tr></thead>
      <tbody>{rows.slice(0, shown).map((row, at) => <tr key={at}>{columns.map(i => <td key={i} data-align={sides[i]}>{row[i]}</td>)}</tr>)}</tbody>
    </table></div>
    {rows.length > shown && <Button variant="ghost" onClick={() => show(shown + step)}>
      {ui("desk.moreRows", { shown: String(shown), count: String(rows.length) })}
    </Button>}
  </>;
}
