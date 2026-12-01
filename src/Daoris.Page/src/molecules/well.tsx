import { Box } from "../atoms/box.tsx";
import { Code, Text } from "../atoms/text.tsx";
import "./well.css";

/// Text as it was written, in mono (a file's text), under its caption; a long one scrolls inside.
export function Well({ caption, text, data }: { caption?: string; text: string; data?: string }) {
  return <Box className="well" data={data}>{caption ? <Text tone="faint">{caption}</Text> : null}<Code block>{text}</Code></Box>;
}
