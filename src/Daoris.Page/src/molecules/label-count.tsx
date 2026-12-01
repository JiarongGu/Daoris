import { number } from "../core/translate.ts";
import { Badge } from "../atoms/badge.tsx";
import { Box } from "../atoms/box.tsx";
import { Heading } from "../atoms/text.tsx";

/// A heading with how many stand under it: the count the owner reads at a glance.
export function LabelCount({ label, count }: { label: string; count: number }) {
  return <Box className="label-count"><Heading>{label}</Heading><Badge words={number(count)} tone="count" /></Box>;
}
