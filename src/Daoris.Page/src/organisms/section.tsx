import { Fragment } from "react";
import { counted, show } from "../core/translate.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Disclosure } from "../atoms/disclosure.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import { LabelCount } from "../molecules/label-count.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { RowList } from "./row-list.tsx";
import "./section.css";

/// One setting on its section's fold line: its label and the value it holds (the title of the option it picked, or the words it holds), as its unit states them.
function Value({ id }: { id: string }) {
  const row = useRow(id);
  const picked = useRow(row?.form?.pickLabel ? row.form.initial ?? "" : "");
  if (!row) return null;
  return <Text tone="faint">{show(row.title)}: {picked ? show(picked.title) : row.form?.initial ?? ""}</Text>;
}

/// A section the core chose: its title with how many stand under it (in amber where the core says it waits on the owner), the acts it offers (Home's *Caught up*),
/// and its rows in its order. One the core says is folded (its class is `fold`, or `fold-open` where it stands open) shows its members' values on the fold line.
export function Section({ id }: { id: string }) {
  const row = useRow(id);
  const press = usePress();
  if (!row) return null;
  const head = <LabelCount label={show(row.title)} count={counted(row.title)} state={row.state} />;
  if (row.class === "fold" || row.class === "fold-open")
    return (
      <Box as="section" className="section folded" data={id}>
        <Disclosure open={row.class === "fold-open"} summary={<><Icon name="chevron" />{head}<Box className="section-values">{row.children.map((child, at) => <Fragment key={child}>{at > 0 ? " · " : ""}<Value id={child} /></Fragment>)}</Box></>}>
          {row.children.length > 0 ? <RowList parentId={id} /> : null}
        </Disclosure>
        {row.detail ? <Text tone="faint">{show(row.detail)}</Text> : null}
      </Box>
    );
  return (
    <Box as="section" className="section" data={id}>
      <Box className="section-head">
        {head}
        <RowActs row={row} press={press} primary={false} />
      </Box>
      {row.children.length > 0 ? <RowList parentId={id} /> : null}
      {row.detail ? <Text tone="faint">{show(row.detail)}</Text> : null}
    </Box>
  );
}
