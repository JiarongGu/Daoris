import { blocks, type Inline } from "../core/prose.ts";
import { Box } from "../atoms/box.tsx";
import { Link } from "../atoms/button.tsx";
import { Code, Paragraph, Text } from "../atoms/text.tsx";
import "./prose.css";

function Run({ run }: { run: Inline }) {
  switch (run.kind) {
    case "code": return <Code>{run.text}</Code>;
    case "strong": return <Text tone="strong">{run.text}</Text>;
    case "link": return <Link href={run.href ?? run.text}>{run.text}</Link>;
    default: return <>{run.text}</>;
  }
}

/// Authored text at the reading size: paragraphs, lists, inline code, code blocks, bold and links, as written. `lang` is the text's own, so a Chinese window
/// holds an English passage with English leading.
export function Prose({ text, lang }: { text: string; lang?: string }) {
  return (
    <Box className="prose">
      {blocks(text).map((block, n) => {
        if (block.kind === "code") return <Code key={n} block>{block.text}</Code>;
        if (block.kind === "list") {
          return <Box key={n} as="ul" className={block.ordered ? "prose-list ordered" : "prose-list"}>{block.items.map((item, i) => <Box key={i} as="li">{item.map((run, r) => <Run key={r} run={run} />)}</Box>)}</Box>;
        }
        return <Paragraph key={n} lines lang={lang}>{block.runs.map((run, r) => <Run key={r} run={run} />)}</Paragraph>;
      })}
    </Box>
  );
}
