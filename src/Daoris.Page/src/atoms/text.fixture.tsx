import { ui } from "../core/translate.ts";
import { Box } from "./box.tsx";
import { Code, Heading, Paragraph, Text } from "./text.tsx";

const tones = ["", "soft", "faint", "strong", "mono", "title"];

/// The three headings, each tone, a paragraph of chrome, authored lines, authored text in its own language, and code inline and as a block.
export function Fixture() {
  return (
    <Box className="gallery-stack">
      <Heading level={1}>{ui("keys.title")}</Heading>
      <Heading level={2}>{ui("boundary.headline")}</Heading>
      <Heading level={3}>{ui("side.label")}</Heading>
      <Box className="gallery-row">{tones.map((tone) => <Text key={tone} tone={tone}>{tone || "plain"} {ui("state.waiting")}</Text>)}</Box>
      <Paragraph>{ui("boundary.behind")}</Paragraph>
      <Paragraph tone="soft" lines>{"Authored lines,\nkept as written: “quoted”, an ellipsis… and a dash — here."}</Paragraph>
      <Paragraph lang="zh-Hans">作者写的中文：“引号”、省略号……和破折号——保持原样。</Paragraph>
      <Paragraph>Run <Code>npm run build</Code> in the page's folder.</Paragraph>
      <Code block>{"node capture.ts\nnode --test check-css.test.ts"}</Code>
    </Box>
  );
}
