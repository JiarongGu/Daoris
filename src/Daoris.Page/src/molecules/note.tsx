import type { ReactNode } from "react";
import { Box } from "../atoms/box.tsx";
import { Paragraph } from "../atoms/text.tsx";
import "./note.css";

/// A sentence said where it matters: `plain`, `you` (what waits on the owner), `caution` or `fail` (a refusal, said whole where it was pressed). It is a status
/// region, so assistive tools hear it when it arrives; with nothing to say it draws nothing.
export function Note({ tone = "plain", children }: { tone?: "plain" | "you" | "caution" | "fail"; children?: ReactNode }) {
  return <Box className={`note ${tone}`} role="status">{children ? <Paragraph lines>{children}</Paragraph> : null}</Box>;
}
