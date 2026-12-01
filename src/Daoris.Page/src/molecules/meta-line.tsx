import type { ReactNode } from "react";
import { Box } from "../atoms/box.tsx";
import { Cut } from "../atoms/cut.tsx";
import { Text } from "../atoms/text.tsx";
import "./meta-line.css";

/// Items of one line of metadata, joined by a middle dot; an item that is missing leaves no dot behind. A string is drawn as faint text (a long unbroken one cut in its middle), a node (the *until* molecule) as it is.
export function MetaLine({ items }: { items: (ReactNode | false)[] }) {
  return <Box className="meta-line">{items.filter(i => i !== null && i !== undefined && i !== false && i !== "").map((item, n) => typeof item === "string" ? <Text key={n} tone="faint"><Cut text={item} /></Text> : <Box key={n}>{item}</Box>)}</Box>;
}
