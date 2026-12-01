import type { Row } from "../gen/contract.ts";
import { show } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Age } from "../atoms/time.tsx";
import { StateMark } from "./state-mark.tsx";
import { Until } from "./until.tsx";
import "./state-line.css";

/// What a row stands at, in one line: its state, the cause its unit worded (*Waiting on reviewer: nobody is cast*), until when where the wait has a deadline, and how
/// long it has stood so, drawn from the row's `Since` (the moment its unit says it came to stand there).
export function StateLine({ row }: { row: Row }) {
  return (
    <Box className="state-line">
      <StateMark state={row.state} />
      {row.waitsOn ? <Text tone="soft">{show(row.waitsOn)}</Text> : null}
      {row.deadline ? <Until iso={row.deadline} /> : null}
      {row.since ? <Age iso={row.since} /> : null}
    </Box>
  );
}
