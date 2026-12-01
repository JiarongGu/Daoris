import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Well } from "../atoms/well.tsx";
import "./passage.css";

/// A text as it was written (a file's text) in its well, under its caption where it has one.
export function Passage({ caption, text, data }: { caption?: string; text: string; data?: string }) {
  return <Box className="passage" data={data}>{caption ? <Text tone="faint">{caption}</Text> : null}<Well>{text}</Well></Box>;
}
