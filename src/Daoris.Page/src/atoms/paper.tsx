import { useState } from "react";
import { column, type Item, type Leaf, type Line, type Sheet } from "@daoris/documents";
import { ui, wording } from "../core/translate.ts";
import { Button } from "./button.tsx";
import { Flow } from "./document.tsx";
import "./paper.css";

export { Flow };
const step = 200;

/// One sheet as a spreadsheet shows it: letters above, numbers beside, merged cells whole and a formula in the tip of its cell.
export function SheetView({ sheet }: { sheet: Sheet }) {
  const [shown, show] = useState(step);
  const wide = Math.min(256, sheet.rows.reduce((most, row) => Math.max(most, row.length), 0)), columns = Array.from({ length: wide }, (_, i) => i);
  return <>
    <div className="grid sheet-view" role="region" aria-label={sheet.name} tabIndex={0}><table>
      <thead><tr><th aria-hidden="true" />{columns.map(i => <th key={i} scope="col">{column(i)}</th>)}</tr></thead>
      <tbody>{sheet.rows.slice(0, shown).map((row, y) => <tr key={y}><th scope="row">{y + 1}</th>{columns.map(x => {
        const cell = row[x];
        return !cell?.covered && <td key={x} align={cell?.side} colSpan={cell?.wide} rowSpan={cell?.tall} className={cell?.strong ? "strong" : undefined}
          title={cell?.formula ? ui("desk.formula", { formula: cell.formula }) : undefined}>{cell?.text}</td>;
      })}</tr>)}</tbody>
    </table></div>
    {sheet.rows.length > shown && <Button variant="ghost" onClick={() => show(shown + step)}>{ui("desk.moreRows", { shown: String(shown), count: String(sheet.rows.length) })}</Button>}
  </>;
}

function Lines({ body }: { body: Line[] }) {
  return body.map((line, i) => <p key={i} data-side={line.side} style={{ fontSize: line.size, marginInlineStart: (line.depth ?? 0) * line.size }}>
    {line.bullet && <span>{line.bullet} </span>}
    {line.runs.map((run, at) => <span key={at} style={{ color: run.color, fontSize: run.size, fontWeight: run.strong ? "bold" : undefined, fontStyle: run.slant ? "italic" : undefined, textDecoration: run.under ? "underline" : undefined }}>{run.text}</span>)}
    {!line.runs.length && "\u00a0"}
  </p>);
}

function Part({ item }: { item: Item }) {
  switch (item.kind) {
    case "path": return <path d={item.d} fill={item.fill ?? "none"} fillRule={item.hollow ? "evenodd" : undefined} stroke={item.edge} strokeWidth={item.width} />;
    case "picture": return <image href={item.src} width={1} height={1} preserveAspectRatio="none" transform={`matrix(${item.at.join(" ")})`}>{item.alt && <title>{item.alt}</title>}</image>;
    case "words": return <text x={item.x} y={item.y} fontSize={item.size} fill={item.color === "none" ? "transparent" : item.color} textLength={item.width > 0 && item.text.length > 1 ? item.width : undefined} lengthAdjust="spacingAndGlyphs"
      fontWeight={item.strong ? "bold" : undefined} fontStyle={item.slant ? "italic" : undefined} className={item.fixed ? "fixed" : undefined} transform={item.turn ? `rotate(${item.turn} ${item.x} ${item.y})` : undefined}>{item.text}</text>;
    case "box": return <g transform={item.turn ? `rotate(${item.turn} ${item.x + item.width / 2} ${item.y + item.height / 2})` : undefined}>
      {(item.fill || item.edge) && <rect x={item.x} y={item.y} width={item.width} height={item.height} rx={item.round ? Math.min(item.width, item.height) / 6 : undefined} fill={item.fill ?? "none"} stroke={item.edge} />}
      {item.body.length > 0 && <foreignObject x={item.x} y={item.y} width={item.width} height={Math.max(1, item.height)}><div className="leaf-box" data-stand={item.stand}><Lines body={item.body} /></div></foreignObject>}
    </g>;
  }
}

/// Pages as they were laid out. Each is drawn as the reader comes near it, so a long one opens as fast as a short one.
export function Leaves({ leaves, zoom }: { leaves: Leaf[]; zoom: number }) {
  const [shown, show] = useState(20);
  return <>
    {leaves.slice(0, shown).map((leaf, i) => <figure key={i} className="leaf">
      <svg viewBox={`0 0 ${leaf.width} ${leaf.height}`} width={`${zoom}%`} role="img" aria-label={wording("page", String(i + 1))}>
        <rect width={leaf.width} height={leaf.height} fill={leaf.fill} />{leaf.items.map((item, at) => <Part key={at} item={item} />)}
      </svg>
      <figcaption>{i + 1} / {leaves.length}{leaf.notes && <details><summary>{ui("desk.notes")}</summary><p>{leaf.notes}</p></details>}</figcaption>
    </figure>)}
    {leaves.length > shown && <Button onClick={() => show(shown + 20)}>{ui("desk.moreRows", { shown: String(shown), count: String(leaves.length) })}</Button>}
  </>;
}
