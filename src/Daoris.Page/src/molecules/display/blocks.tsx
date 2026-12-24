import { Component, useMemo, type ReactNode } from "react";
import { phrase, useRenderer, type DisplayBlock, type Renderer, type Visit } from "../../core/display.ts";
import { lang, ui } from "../../core/translate.ts";
import { Callout, Stacked, Titled } from "../../atoms/display/arrange.tsx";
import { CodeBlock } from "../../atoms/code.tsx";
import { Rich, RichLine } from "../../atoms/display/rich.tsx";
import { Tag } from "../../atoms/display/tone.tsx";
import { Text } from "../../atoms/text.tsx";

type Why = "unknown" | "unreadable" | "failed";

/// What the window shows of a block it cannot draw: the author's own words for it, the pieces inside it, and only then the data. A kind
/// nobody here knows is no fault, so it takes a quiet line. Data its renderer cannot use is one, and says so.
function Undrawn({ block, visit, inline, why }: { block: DisplayBlock; visit: Visit; inline: boolean; why: Why }) {
  const words = phrase(block.text), items = Array.isArray(block.items) ? block.items : [], kind = block.kind;
  if (inline) return words ? <RichLine text={words} visit={visit} /> : <Tag tone={why === "unknown" ? "plain" : "warn"}>{kind}</Tag>;
  const told = !!words || items.length > 0;
  return <Stacked>
    {(why !== "unknown" || !told) && <Callout tone={why === "unknown" ? "plain" : "warn"} title={ui(`display.${why}`, { kind })} />}
    {words && <Rich text={words} visit={visit} />}
    {items.length > 0 && <Blocks blocks={items} visit={visit} />}
    {why === "unknown" && told && <Text tone="caption">{ui("display.asText", { kind })}</Text>}
    {(why !== "unknown" || !told) && block.data !== undefined && <Titled folded title={ui("display.data")}>
      <CodeBlock language="json" text={JSON.stringify(block.data, null, 2)} />
    </Titled>}
  </Stacked>;
}

/// A renderer that throws takes only its own block with it. The next content of the block gets another try.
class Guard extends Component<{ block: DisplayBlock; otherwise: ReactNode; children: ReactNode }, { block?: DisplayBlock; failed: boolean }> {
  override state: { block?: DisplayBlock; failed: boolean } = { failed: false };
  static getDerivedStateFromError() { return { failed: true }; }
  static getDerivedStateFromProps({ block }: { block: DisplayBlock }, state: { block?: DisplayBlock }) {
    return block === state.block ? null : { block, failed: false };
  }
  override render() { return this.state.failed ? this.props.otherwise : this.props.children; }
}

function readBy(renderer: Renderer<unknown>, block: DisplayBlock): unknown {
  try { return renderer.read(block.data, block); }
  catch { return undefined; }
}

/// One block, drawn by whoever knows its kind. `inline` asks for what fits a line or a cell.
export function Shown({ block, visit, inline = false }: { block: DisplayBlock; visit: Visit; inline?: boolean }) {
  const renderer = useRenderer(block.kind);
  const value = useMemo(() => renderer && readBy(renderer, block), [renderer, block, lang]);
  const undrawn = (why: Why) => <Undrawn block={block} visit={visit} inline={inline} why={why} />;
  if (!renderer) return undrawn("unknown");
  if (value === undefined) return undrawn("unreadable");
  const { Draw } = renderer;
  return <Guard block={block} otherwise={undrawn("failed")}><Draw value={value} block={block} visit={visit} inline={inline} /></Guard>;
}

/// Blocks one under another. Each keeps what the person opened or sorted in it while its content changes.
export function Blocks({ blocks, visit }: { blocks: readonly DisplayBlock[]; visit: Visit }) {
  return <>{blocks.map((block, i) => <Shown key={`${i}/${block.kind}`} block={block} visit={visit} />)}</>;
}
