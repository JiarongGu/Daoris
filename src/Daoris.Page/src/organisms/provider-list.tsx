import { useState } from "react";
import type { Row } from "../gen/contract.ts";
import { show, ui } from "../core/translate.ts";
import { filterShown, matches } from "../core/providers.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Field } from "../atoms/field.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import "./provider-list.css";

/// One provider: its name, the line that says what it is, where its adapter stands (not installed, installing, its version, updating, or that a job failed) and its acts (*Install* first, then *Sign in*, and where the provider keeps one, *Use this
/// machine's own sign-in*). It draws nothing where the filter does not match what it says.
function Provider({ id, query }: { id: string; query: string }) {
  const row = useRow(id);
  const press = usePress();
  if (!row) return null;
  const name = show(row.title), about = row.detail ? show(row.detail) : "";
  if (!matches(`${name} ${about}`, query)) return null;
  return (
    <Box as="li" className="provider" data={row.id}>
      <Box className="provider-words">
        <Text tone="strong">{name}</Text>
        <Text tone="soft">{about}</Text>
        {row.waitsOn ? <Text tone="faint">{show(row.waitsOn)}</Text> : null}
        {row.state === "Working" || row.state === "Failed" ? <StateMark state={row.state} /> : null}
      </Box>
      <RowActs row={row} press={press} primary={false} />
    </Box>
  );
}

/// The providers an account can be added of, one row each; a filter box stands over them once the list is longer than a screenful. No name is asked: the owner picks
/// a provider and signs in.
export function ProviderList({ row }: { row: Row }) {
  const [query, setQuery] = useState("");
  return (
    <Box as="section" className="provider-list" label={show(row.title)}>
      <Heading level={3}>{show(row.title)}</Heading>
      {row.detail ? <Text tone="faint">{show(row.detail)}</Text> : null}
      {filterShown(row.children.length) ? <Field label={ui("providers.filter")} value={query} onChange={setQuery} /> : null}
      <Box as="ul" className="provider-rows">{row.children.map((id) => <Provider key={id} id={id} query={query} />)}</Box>
    </Box>
  );
}
