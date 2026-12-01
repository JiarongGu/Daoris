import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import "./meta-line.css";

/// Items of one line of metadata, joined by a middle dot; an item that is missing leaves no dot behind.
export function MetaLine({ items }: { items: (string | null | undefined | false)[] }) {
  return <Box className="meta-line">{items.filter((i): i is string => Boolean(i)).map((item, n) => <Text key={n} tone="faint">{item}</Text>)}</Box>;
}
