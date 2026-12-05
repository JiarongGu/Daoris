import { useContext } from "react";
import type { Row } from "../gen/contract.ts";
import { BoardFilter } from "../core/board.ts";
import { marked, matches } from "../core/filter.ts";
import { show } from "../core/translate.ts";
import { useRow, type Press } from "../core/views.tsx";
import { Disclosure } from "../atoms/disclosure.tsx";
import { Link } from "../atoms/button.tsx";
import { Heading } from "../atoms/text.tsx";
import { Card } from "../molecules/card.tsx";
import { EntryLine } from "../molecules/entry-line.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { RowView } from "./row-view.tsx";
import { Setting } from "./setting.tsx";
import "./entry.css";

/// A child the closed line draws (its class is `glance`) is not drawn again in the body.
function Held({ id }: { id: string }) {
  const row = useRow(id);
  if (!row || row.class?.split(" ").includes("glance")) return null;
  return <RowView id={id} />;
}

/// A row as one line that opens in place (a wait of Home's Needs you, a rule, an audit line): its state mark, title (one line, cut, a link where the row says what it opens), detail, its glance facts and the state's word with what it waits on and until when;
/// opened (the core says so by the class `fold-open`, else `fold`) the title whole on its own line (it wraps there), then its other children, each as its own shape says, and its acts. The box over the board narrows it by its words.
export function EntryRow({ row, press }: { row: Row; press: Press }) {
  const { query } = useContext(BoardFilter);
  const title = show(row.title);
  if (!matches(`${title} ${row.detail ? show(row.detail) : ""}`, query)) return null;
  const heading = <Heading level={3} title={title}>{title}</Heading>;
  return (
    <Card as="section" className={marked(row, "stated") ? "entry-card entry stated" : "entry-card entry"} label={title} state={row.state} data={row.id}>
      <Disclosure open={row.class?.split(" ").includes("fold-open") ?? false} summary={<EntryLine row={row} name={row.opens ? <Link href={`#${row.opens}`}>{heading}</Link> : heading} sub={row.detail ? show(row.detail) : undefined} sentence={row.waitsOn ? show(row.waitsOn) : undefined} />}>
        {row.children.map((id) => <Held key={id} id={id} />)}
        {row.form ? <Setting row={row} press={press} /> : <RowActs row={row} press={press} primary={false} />}   {/* a rule's pattern is edited in its entry, with its own acts */}
      </Disclosure>
    </Card>
  );
}
