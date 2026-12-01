import { show } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { StateMark } from "./state-mark.tsx";
import "./phase-list.css";

/// One step of a longer act: its mark, its words, and where the row says it began (a step in flight) or why it failed (its detail). A step still to come is
/// drawn faint by its state, never by a rule here.
function Step({ id }: { id: string }) {
  const row = useRow(id);
  if (!row || row.shape !== "Phase") return null;   // a row named beside the steps (an account's plan and windows) is drawn by its card
  return (
    <Box as="li" className="phase" data-state={row.state}>
      <StateMark state={row.state} quiet />
      <Box className="phase-words">
        <Text tone="strong">{show(row.title)}</Text>
        {row.detail ? <Text tone="soft">{show(row.detail)}</Text> : null}
      </Box>
      {row.since ? <Time iso={row.since} brief /> : null}
    </Box>
  );
}

/// The steps a row names as children, in the order it gives them, drawn again in place as each changes; nothing where it names none.
export function PhaseList({ ids, label }: { ids: string[]; label: string }) {
  return ids.length === 0 ? null : <Box as="ul" className="phase-list" label={label}>{ids.map((id) => <Step key={id} id={id} />)}</Box>;
}
