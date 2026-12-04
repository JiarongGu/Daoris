import { show, ui } from "../core/translate.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Disclosure } from "../atoms/disclosure.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { RowList } from "./row-list.tsx";
import "./machine.css";

/// The machine: what the scheduler runs and what it holds back, each waiting piece of work with its reason and the time it starts anyway (the rows say them). Beside the board where the pane
/// has room (the stylesheet says where), a closed fold after it where it has not, its line saying how many run and wait.
export function MachinePanel() {
  const row = useRow("machine");
  if (!row) return null;
  const counts = row.detail ? show(row.detail) : "";
  return (
    <Box className="machine" data="machine">
      <Box as="aside" className="machine-panel" label={ui("machine.fold")}>
        <Box className="machine-head"><StateMark state={row.state} quiet /><Heading level={2}>{show(row.title)}</Heading><Text tone="faint">{counts}</Text></Box>
        <RowList parentId="machine" tight />
      </Box>
      <Box className="machine-fold">
        <Disclosure summary={<><Icon name="chevron" /><StateMark state={row.state} quiet /><Text tone="strong">{show(row.title)}</Text><Text tone="faint">{counts}</Text></>}>
          <RowList parentId="machine" tight />
        </Disclosure>
      </Box>
    </Box>
  );
}
