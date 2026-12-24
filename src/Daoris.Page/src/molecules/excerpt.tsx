import { useState } from "react";
import { TextButton } from "@daoris/ui/foundation";
import { long, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Document } from "../atoms/document.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";

/// Someone's words among other things: long ones start as their first lines and open where they stand. Short ones are never cut.
/// A result is written to be read, so `article` lays it out once it is open.
export function Excerpt({ text, tone, article }: { text: string; tone?: "soft" | "read"; article?: boolean }) {
  const [whole, show] = useState(false);
  const cut = long(text);
  return <Box layout="stack">
    {article && (whole || !cut) ? <Document text={text} breaks /> : <Paragraph tone={tone} lines clamp={cut && !whole}>{text}</Paragraph>}
    {cut && <Text tone="caption"><TextButton tone="neutral" aria-expanded={whole} onClick={() => show(!whole)}>{ui(whole ? "show.less" : "show.more")}</TextButton></Text>}
  </Box>;
}
