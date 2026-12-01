import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import "./said-head.css";

/// The head of an agent's words: who said them (the agent, as written), the tier that ran where one did, and when.
export function SaidHead({ who, tier, iso }: { who?: string; tier?: string; iso: string }) {
  return (
    <Box className="said-head">
      <Text tone="strong">{who ?? ui("said.agent")}</Text>
      {tier ? <Text tone="faint">{ui("evidence.tier", { tier })}</Text> : null}
      <Time iso={iso} brief />
    </Box>
  );
}
