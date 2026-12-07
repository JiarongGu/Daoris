import type { RowState } from "../gen/contract.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { StateMark, StateWord } from "./state-mark.tsx";

// Every state: the compiler fails this list where one is added or gone.
const states = { Idle: 1, Todo: 1, Working: 1, Waiting: 1, NeedsYou: 1, Done: 1, Failed: 1, Stopped: 1, Off: 1 } satisfies Record<RowState, 1>;

/// Each state with its word, quiet, with what follows in its tone, and its word alone.
export function Fixture() {
  return (
    <Box className="gallery-stack">
      {(Object.keys(states) as RowState[]).map((state) => (
        <Box key={state} className="gallery-row">
          <StateMark state={state} /><StateMark state={state} quiet /><StateMark state={state}><Text>· 3</Text></StateMark><StateWord state={state} />
        </Box>
      ))}
    </Box>
  );
}
