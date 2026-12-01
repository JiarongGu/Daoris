import type { RowState } from "../gen/contract.ts";
import { number } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Count } from "../atoms/chip.tsx";
import { Heading } from "../atoms/text.tsx";
import "./label-count.css";

const tones: Partial<Record<RowState, "you">> = { NeedsYou: "you" };

/// A heading with how many stand under it: the count the owner reads at a glance. The section's own state colours it: the owner's amber where the core says the
/// section waits on them, neutral otherwise.
export function LabelCount({ label, count, state }: { label: string; count: number; state: RowState }) {
  return <Box className="label-count"><Heading level={3}>{label}</Heading><Count tone={tones[state] ?? "neutral"}>{number(count)}</Count></Box>;
}
