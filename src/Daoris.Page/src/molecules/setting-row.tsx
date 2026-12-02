import type { ReactNode } from "react";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import "./setting-row.css";

/// A setting's row: its label with the hint under it (where its value comes from, and when, where it says) on one side, its control and acts on the other, and a note under both; narrow,
/// they stack.
export function SettingRow({ label, hint, control, note, data }: { label: string; hint?: ReactNode; control: ReactNode; note?: ReactNode; data?: string }) {
  return (
    <Box className="setting-row" data={data}>
      <Box className="setting-row-label"><Text tone="strong">{label}</Text>{hint ? <Text tone="faint">{hint}</Text> : null}</Box>
      <Box className="setting-row-control">{control}</Box>
      {note}
    </Box>
  );
}
