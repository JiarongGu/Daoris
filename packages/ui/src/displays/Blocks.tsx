import { memo, Suspense, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { DataTree } from "../data/index.ts";
import { Button } from "../foundation/Button.tsx";
import { InlineMessage } from "../foundation/Feedback.tsx";
import { numberFormat } from "../foundation/format.ts";
import { useLatest } from "../foundation/hooks.ts";
import { Loading } from "../foundation/Loading.tsx";
import { InlineCode } from "../foundation/Text.tsx";
import { cx, type RootProps } from "../foundation/utils.ts";
import { useWords } from "../foundation/words.tsx";
import { DisplayBoundary } from "./Boundary.tsx";
import { blockKeys, isDisplayBlock, useKept } from "./core.ts";
import { SpotContext, useHost, useSpot } from "./Host.tsx";
import type { DisplayBlock, DisplayCell, DisplayDrawing, DisplayRenderer, DisplaySpot } from "./types.ts";
import "./displays.css";

/** 套到这一层就不再往里画。装着自己的内容也停得下来。 */
const DEEPEST = 12;

type Reading = { fine: true; value: unknown } | { fine: false; error?: unknown };

function readWith(renderer: DisplayRenderer, block: DisplayBlock): Reading {
  if (!renderer.read) return { fine: true, value: block.data };
  try {
    const value: unknown = renderer.read(block.data, block);
    return value === undefined ? { fine: false } : { fine: true, value };
  } catch (error) {
    return { fine: false, error };
  }
}

const sound = (block: unknown): DisplayBlock => isDisplayBlock(block) ? block : { kind: "?", data: block };
const wordsOf = (block: DisplayBlock): string | undefined => typeof block.text === "string" && block.text.trim() ? block.text : undefined;
const insideOf = (block: DisplayBlock): readonly DisplayBlock[] => Array.isArray(block.items) ? block.items : [];

function brief(value: unknown): string {
  const above: unknown[] = [];
  try {
    return JSON.stringify(value, function (this: unknown, _, it: unknown) {
      if (typeof it === "bigint") return String(it);
      if (typeof it !== "object" || it === null) return it;
      while (above.length > 0 && above.at(-1) !== this) above.pop();
      // 绕回上面某一层的，写个省略号就停。
      if (above.includes(it)) return "…";
      above.push(it);
      return it;
    }) ?? String(value);
  } catch { return String(value); }
}

/** 绕回自己的、带着函数或大整数的数据摊不成一棵树，只给一行。 */
function spreads(data: unknown) {
  try { return JSON.stringify(data) !== undefined; } catch { return false; }
}

/** 没有画法时能给的：先是它自己的话，再是里面的块，都没有才是数据本身。 */
function Plain({ block, inline }: { block: DisplayBlock; inline: boolean }) {
  const { words } = useHost();
  const text = wordsOf(block);
  const inside = insideOf(block);
  if (inline) {
    if (text !== undefined) return <>{text}</>;
    if (inside.length > 0) return <DisplayBlocks blocks={inside} layout="inline" />;
    return block.data === undefined ? <>—</> : <InlineCode className="du-displays-brief">{brief(block.data)}</InlineCode>;
  }
  return (
    <>
      {text !== undefined && <p className="du-displays-words">{text}</p>}
      <DisplayBlocks blocks={inside} />
      {text === undefined && inside.length === 0 && block.data !== undefined && (spreads(block.data)
        ? <DataTree label={words.raw(block.kind)} value={block.data} search={false} height={240} />
        : <InlineCode className="du-displays-brief">{brief(block.data)}</InlineCode>)}
    </>
  );
}

/** 画法还在路上：先看文字，再说一声正在来。 */
function Arriving({ block, inline }: { block: DisplayBlock; inline: boolean }) {
  const { words } = useHost();
  const text = wordsOf(block);
  if (inline) return <>{text ?? "…"}</>;
  return <>{text !== undefined && <p className="du-displays-words">{text}</p>}<Loading layout="inline" label={words.arriving} className="du-displays-arriving" /></>;
}

interface BlockProps { block: DisplayBlock; name: string; inline: boolean }

const Block = memo(function Block({ block, name, inline }: BlockProps) {
  const { find, visit: go, leads, tell, words } = useHost();
  const outer = useSpot();
  const spot = useMemo<DisplaySpot>(() => ({ ...outer, path: [...outer.path, name] }), [outer, name]);
  const entry = useMemo(() => find(block.kind), [find, block.kind]);
  const renderer = entry === "pending" ? undefined : entry;
  const reading = useMemo(() => renderer && readWith(renderer, block), [renderer, block]);

  // 新数据读不懂时，留着同一种画法画出来的上一份，排序和展开都还在。
  const last = useRef<{ renderer: DisplayRenderer; block: DisplayBlock; value: unknown }>(undefined);
  const now = renderer && reading?.fine ? { renderer, block, value: reading.value } : undefined;
  useLayoutEffect(() => { if (now) last.current = now; });
  const shown = now ?? (renderer && last.current?.renderer === renderer ? last.current : undefined);

  const trouble = entry === undefined ? "unknown" : reading && !reading.fine ? "unread" : undefined;
  const report = useLatest((reason: "unknown" | "unread") => {
    const error = reading && !reading.fine ? reading.error : undefined;
    tell({ ...spot, reason, block, ...(error === undefined ? {} : { error }) });
  });
  useEffect(() => { if (trouble) report(trouble); }, [trouble, block.kind, report]);

  const visit = useCallback<DisplayDrawing["visit"]>((to, options) => { go({ ...spot, to, newWindow: options?.newWindow ?? false }); }, [go, spot]);
  const [drawnBlock, value] = [shown?.block, shown?.value];
  // 元素没换，React 就不会再走进去。面板别处更新时，这一块一动不动。
  const drawing = useMemo(
    () => renderer && drawnBlock && <renderer.Draw value={value} block={drawnBlock} inline={inline} visit={visit} leads={leads} />,
    [renderer, value, drawnBlock, inline, visit, leads],
  );

  const plain = trouble && !shown ? <Plain block={block} inline={inline} /> : entry === "pending" ? <Arriving block={block} inline={inline} /> : null;
  const say = trouble === "unknown" ? words.unknown(block.kind) : trouble === "unread" ? shown ? words.unreadKept : words.unread(block.kind) : undefined;
  const Tag = inline ? "span" : "div";
  return (
    <SpotContext value={spot}>
      <Tag className={inline ? "du-displays-inline-block" : "du-displays-block"} data-kind={block.kind} data-trouble={trouble} title={inline ? say : undefined}>
        {say && !inline ? <InlineMessage tone={trouble === "unread" ? "warning" : "neutral"} live={false} className="du-displays-say">{say}</InlineMessage> : null}
        {/* 退回去的内容也可能画不出来，同样只坏这一处。 */}
        {plain && <DisplayBoundary resetOn={[block]} block={block} inline={inline}>{plain}</DisplayBoundary>}
        {drawing && shown && (
          <DisplayBoundary resetOn={[renderer, shown.block]} block={shown.block} inline={inline} title={inline ? wordsOf(shown.block) : undefined}
            instead={wordsOf(shown.block) && <p className="du-displays-words">{shown.block.text}</p>}>
            <Suspense fallback={<Arriving block={shown.block} inline={inline} />}>{drawing}</Suspense>
          </DisplayBoundary>
        )}
      </Tag>
    </SpotContext>
  );
});

export interface DisplayBlocksProps extends Pick<RootProps, "className" | "style"> {
  blocks: readonly DisplayBlock[] | undefined;
  /** stack 从上往下；columns 够宽就并排；inline 排在一行字里。 */
  layout?: "stack" | "columns" | "inline";
  /** 一次最多画几块，剩下的按一下再画。默认 60。 */
  limit?: number;
}

/** 按种类把每块交给它的画法。一块没有画法、读不懂或者画出错，都只影响它自己。画法里也用它来放里面的块。 */
export function DisplayBlocks({ blocks, layout = "stack", limit = 60, className, style }: DisplayBlocksProps) {
  const { words } = useHost();
  const deep = useSpot().path.length >= DEEPEST;
  const kept = useKept(blocks);
  const [pages, setPages] = useState(1);
  const all = useMemo(() => {
    const list = (Array.isArray(kept) ? kept as readonly unknown[] : []).map(sound);
    const names = blockKeys(list);
    return list.map((block, at) => ({ block, name: names[at] }));
  }, [kept]);
  if (all.length === 0) return null;
  if (deep) return <InlineMessage style={style} live={false} className="du-displays-say">{words.tooDeep}</InlineMessage>;
  const inline = layout === "inline";
  const rest = all.length - pages * limit;
  const Tag = inline ? "span" : "div";
  return (
    <Tag style={style} className={cx("du-displays-blocks", className)} data-layout={layout}>
      {all.slice(0, pages * limit).map(({ block, name }) => <Block key={name} name={name} block={block} inline={inline} />)}
      {rest > 0 && <Button size="sm" variant="ghost" icon="chevronDown" className="du-displays-rest" onClick={() => setPages(pages + 1)}>{words.rest(Math.min(rest, limit))}</Button>}
    </Tag>
  );
}

export interface DisplayValueProps {
  value: DisplayCell;
  /** 没有值时写什么，默认“—”。 */
  empty?: ReactNode;
}

/** 一行字或一个格子里的值。文字和数字直接写，块交给它的画法画成行内的样子。 */
export function DisplayValue({ value, empty = "—" }: DisplayValueProps) {
  const { words } = useHost();
  const { locale } = useWords();
  const kept = useKept(value);
  if (kept === undefined || kept === null || kept === "") return <span className="du-displays-none">{empty}</span>;
  if (typeof kept === "boolean") return <>{kept ? words.yes : words.no}</>;
  if (typeof kept === "number") return Number.isFinite(kept) ? <span className="du-foundation-tabular">{numberFormat(locale, { maximumFractionDigits: 2 }).format(kept)}</span> : <span className="du-displays-none">{empty}</span>;
  if (typeof kept === "string") return <>{kept}</>;
  const block = sound(kept);
  return <Block block={block} name={block.kind} inline />;
}
