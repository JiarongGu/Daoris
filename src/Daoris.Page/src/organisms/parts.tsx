import { show } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Chip } from "../atoms/chip.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import "./parts.css";

function Part({ id }: { id: string }) {
  const row = useRow(id);
  return row ? <Chip><StateMark state={row.state} quiet />{show(row.title)}</Chip> : null;
}

/// The rows a row names as children, as chips: a part of a line is its agent, a session of an ask its title, each with its state.
export function Parts({ ids }: { ids: string[] }) {
  return <Box className="parts">{ids.map((id) => <Part key={id} id={id} />)}</Box>;
}
