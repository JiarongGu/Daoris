import { useContext, useState } from "react";
import { AccountFilter } from "../core/accounts.ts";
import { BoardFilter } from "../core/board.ts";
import { marked } from "../core/filter.ts";
import { counted, show, ui } from "../core/translate.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Disclosure } from "../atoms/disclosure.tsx";
import { Field } from "../atoms/field.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import { LabelCount } from "../molecules/label-count.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { RowList } from "./row-list.tsx";
import { RowView } from "./row-view.tsx";
import "./section.css";

/// One setting on its section's fold line: its label and the value it holds (the title of the option it picked, or the words it holds), as its unit states them.
function Value({ id, first }: { id: string; first: boolean }) {
  const row = useRow(id);
  const picked = useRow(row?.form?.pickLabel ? row.form.initial ?? "" : "");
  if (row?.shape !== "Setting") return null;   // a fold line shows the values of settings; the rows of another shape (the earlier threads) have none
  return <Text tone="faint">{first ? "" : " · "}{ui("section.value", { label: show(row.title), value: picked ? show(picked.title) : row.form?.initial ?? "" })}</Text>;
}

/// A section the core says draws its lead beside its members (its class holds `beside`): the members stand as one list, with a filter box over it where Views marked it, and the lead,
/// which the core puts after them, stands at their right where the pane has room and after them where it has not (the stylesheet says where; the rows' order is the core's).
function Beside({ id }: { id: string }) {
  const row = useRow(id);
  const [query, setQuery] = useState("");
  if (!row) return null;
  return (
    <Box as="section" className="section beside" data={id}>
      <Box className="section-head">
        {marked(row, "bare") ? null : <LabelCount label={show(row.title)} count={counted(row.title)} state={row.state} />}
        {marked(row, "filter") ? <Field label={ui("accounts.filter")} value={query} onChange={setQuery} /> : null}
      </Box>
      <AccountFilter.Provider value={query}>
        <Box className="beside-grid">{row.children.map((child) => <RowView key={child} id={child} />)}</Box>
      </AccountFilter.Provider>
      {row.detail ? <Text tone="faint">{show(row.detail)}</Text> : null}
    </Box>
  );
}

/// A section the core chose: its title with how many stand under it (in amber where the core says it waits on the owner), the acts it offers (Home's *Caught up*),
/// and its rows in its order. One the core says is folded (its class is `fold`, or `fold-open` where it stands open) shows its members' values on the fold line.
export function Section({ id }: { id: string }) {
  const row = useRow(id);
  const press = usePress();
  const outer = useContext(BoardFilter);
  const [own, setOwn] = useState("");   // a section's filter box filters its own entries only: Permissions holds two (the rules, History)
  const board = row && marked(row, "filter") ? { query: own, set: setOwn } : outer;
  if (!row) return null;
  const head = <LabelCount label={show(row.title)} count={counted(row.title)} state={row.state} />;
  if (row.class === "fold" || row.class === "fold-open")
    return (
      <Box as="section" className="section folded" data={id}>
        <Disclosure open={row.class === "fold-open"} summary={<><Icon name="chevron" />{head}<Box className="section-values">{row.children.map((child, at) => <Value key={child} id={child} first={at === 0} />)}</Box></>}>
          {row.children.length > 0 ? <RowList parentId={id} /> : null}
        </Disclosure>
        {row.detail ? <Text tone="faint">{show(row.detail)}</Text> : null}
      </Box>
    );
  if (marked(row, "beside")) return <Beside id={id} />;
  return (
    <Box as="section" className="section" data={id}>
      <Box className="section-head">
        {head}
        <RowActs row={row} press={press} primary={false} />
        {marked(row, "filter") ? <Field label={ui(marked(row, "audit") ? "audit.filter" : marked(row, "rules") ? "rules.filter" : "board.filter")} value={board.query} onChange={board.set} /> : null}
      </Box>
      {row.children.length > 0 ? <BoardFilter.Provider value={board}><RowList parentId={id} /></BoardFilter.Provider> : null}
      {row.detail ? <Text tone="faint">{show(row.detail)}</Text> : null}
    </Box>
  );
}
