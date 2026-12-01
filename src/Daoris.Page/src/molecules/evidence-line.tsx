import type { Evidence, Key } from "../gen/contract.ts";
import { instant, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";

const how: Record<string, Key> = { read: "evidence.read", said: "evidence.said", measured: "evidence.measured", guessed: "evidence.guessed" };

/// How a claim is known, as of when, and the model tier that ran where one did: every claim the window shows says it.
export function EvidenceLine({ evidence }: { evidence: Evidence }) {
  const known = how[evidence.how];
  return (
    <Box className="evidence">
      <Text tone="muted">{ui("evidence.line", { how: known ? ui(known) : evidence.how, time: instant(evidence.asOf) })}</Text>
      {evidence.tier ? <Text tone="muted">{ui("evidence.tier", { tier: evidence.tier })}</Text> : null}
    </Box>
  );
}
