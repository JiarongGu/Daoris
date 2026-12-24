import { useMemo } from "react";
import { article, filed, spoken } from "@daoris/documents";
import { Article, InlineMarkdown, useMarkdown } from "@daoris/ui/documents";
import type { Visit } from "../../core/display.ts";
import { partsOf } from "../prose.tsx";
import { Anchor } from "./link.tsx";
import "./rich.css";

const useParts = (visit: Visit) => useMemo(() => partsOf((to, children) => <Anchor to={to} visit={visit}>{children}</Anchor>), [visit]);

/// Authored text with its structure: what an agent, a plugin or a person wrote in Markdown. `small` sets it among other things, and `file` reads it as a
/// file, whose lines may only be wrapped. The panel's own title stands above, so its text begins one level below it.
export function Rich({ text, visit, small, file }: { text: string; visit: Visit; small?: boolean; file?: boolean }) {
  const content = useMarkdown(file ? article(text) : text, file ? filed : spoken);
  return <div className="rich"><Article role="presentation" content={content} parts={useParts(visit)} measure="full" headingShift={2}
    scale={small ? 0.8125 : 0.9375} leading={small ? "tight" : "normal"} style={{ color: "inherit" }} /></div>;
}

/// The same words where only a line fits.
export function RichLine({ text, visit }: { text: string; visit: Visit }) {
  return <InlineMarkdown text={text.replace(/\s*\n\s*/g, " ")} basic parts={useParts(visit)} />;
}
