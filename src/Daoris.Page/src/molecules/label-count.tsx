import { number } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Count } from "../atoms/chip.tsx";
import { Heading } from "../atoms/text.tsx";
import "./label-count.css";

/// A heading with how many stand under it: the count the owner reads at a glance. `you` makes it the owner's amber, for what waits on them.
export function LabelCount({ label, count, you = false }: { label: string; count: number; you?: boolean }) {
  return <Box className="label-count"><Heading level={3}>{label}</Heading><Count tone={you && count > 0 ? "you" : "neutral"}>{number(count)}</Count></Box>;
}
