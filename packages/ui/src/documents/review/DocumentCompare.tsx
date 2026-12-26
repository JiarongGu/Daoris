import { useMemo, useRef, useState, type HTMLAttributes, type ReactNode } from "react";
import { IconButton } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { useControlled, useElementSize, useMergedRef } from "../../foundation/hooks.ts";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { lookProps, type ArticleLook } from "../article/Article.tsx";
import { BlockView } from "../article/Blocks.tsx";
import { ArticleContext, MarksContext, type ArticleParts, type ArticleValue, type LeafMark, type MarkMap } from "../article/context.ts";
import { reveal } from "../core/dom.ts";
import { contentOf, parseMarkdown, type Block, type DocumentContent } from "@daoris/documents";
import { referencesOf, type Source } from "../core/model.ts";
import { blockLabel, compareDocuments } from "../core/revise.ts";
import type { ComparedBlock, LeafChange } from "../core/revise.ts";
import { useDocumentWords } from "../words.tsx";
import "../pages/paged-article.css";
import { Segments } from "../../foundation/Segments.tsx";
import "./compare.css";

export type CompareLayout = "side" | "inline";

export interface DocumentCompareProps extends Omit<HTMLAttributes<HTMLElement>, "content">, Omit<ArticleLook, "measure">, Pick<RootProps<HTMLElement>, "ref"> {
  /** 旧版。字符串按 Markdown 读。 */
  before: DocumentContent | readonly Block[] | string;
  after: DocumentContent | readonly Block[] | string;
  beforeLabel?: ReactNode;
  afterLabel?: ReactNode;
  layout?: CompareLayout;
  onLayoutChange?: (layout: CompareLayout) => void;
  /** 没改动的长段落先收起，只在改动前后各留几段。 */
  onlyChanges?: boolean;
  onOnlyChangesChange?: (only: boolean) => void;
  around?: number;
  /** 两版引用到的资料，停在引用号上时显示。 */
  sources?: readonly Source[] | undefined;
  parts?: ArticleParts;
}

const read = (value: DocumentContent | readonly Block[] | string): DocumentContent => (typeof value === "string" ? parseMarkdown(value) : contentOf(value as DocumentContent | readonly Block[]));

function marksFrom(changes: Map<string, LeafChange[]>, gone: boolean): MarkMap {
  const map = new Map<string, LeafMark[]>();
  for (const [leaf, list] of changes) {
    map.set(leaf, list.flatMap((change, at): LeafMark[] => {
      const id = `${leaf}:${at}`;
      if (change.type !== "gone") return [{ id, variant: change.type, start: change.start, end: change.end }];
      return gone ? [{ id, variant: "removed", start: change.start, end: change.start, ghost: { variant: "removed", text: change.text } }] : [];
    }));
  }
  return map;
}

const nothing = () => undefined;
const noParts: ArticleParts = {};
const noSources: readonly Source[] = [];

type Group = { type: "rows"; rows: ComparedBlock[]; at: number } | { type: "fold"; rows: ComparedBlock[]; at: number };

/** 两个版本对着看。改过的段落仍按文章排版，逐词标出增删；窄处自动合并成一栏。 */
export function DocumentCompare({
  before, after, beforeLabel, afterLabel, layout: givenLayout, onLayoutChange, onlyChanges, onOnlyChangesChange, around = 1, sources = noSources, parts = noParts,
  scale, typeface, leading, indent, justify, className, ref, ...rest
}: DocumentCompareProps) {
  const words = useDocumentWords();
  const root = useRef<HTMLElement>(null);
  const outer = useMergedRef(root, ref);
  const size = useElementSize(root);
  const [layout, setLayout] = useControlled<CompareLayout>(givenLayout, "side", onLayoutChange);
  const [only, setOnly] = useControlled(onlyChanges, false, onOnlyChangesChange);
  const [opened, setOpened] = useState<ReadonlySet<string>>(new Set());
  const [current, setCurrent] = useState(-1);
  const [old, fresh] = useMemo(() => [read(before), read(after)], [before, after]);
  const comparison = useMemo(() => compareDocuments(old, fresh), [old, fresh]);
  const narrow = size !== undefined && size.width < 720;
  const shown: CompareLayout = narrow ? "inline" : layout;

  const value = useMemo<ArticleValue>(() => {
    // 两版共用一套序号，以新版为先
    const references = [fresh, old].map((content) => referencesOf(content.blocks));
    const written = new Map([...(old.footnotes ?? []), ...(fresh.footnotes ?? [])].map((note) => [note.id, note]));
    const notes = [...new Set(references.flatMap((each) => each.notes))];
    const cited = [...new Set(references.flatMap((each) => each.sources))];
    return {
      prefix: "", parts, headingShift: 0, numbers: new Map(), citations: "number", navigate: nothing, toNote: nothing, toReference: nothing,
      notes: new Map(notes.map((id, at) => [id, { number: at + 1, note: written.get(id) }])),
      sources: new Map(sources.map((source) => [source.id, source])), citeNumbers: new Map(cited.map((id, at) => [id, at + 1])),
    };
  }, [parts, sources, old, fresh]);

  const groups = useMemo((): Group[] => {
    const rows = comparison.blocks;
    if (!only) return [{ type: "rows", rows, at: 0 }];
    const near = rows.map((_, at) => rows.slice(Math.max(0, at - around), at + around + 1).some((row) => row.type !== "same"));
    const list: Group[] = [];
    rows.forEach((row, at) => {
      const type = near[at] ? "rows" : "fold";
      const last = list[list.length - 1];
      if (last?.type === type) last.rows.push(row);
      else list.push({ type, rows: [row], at });
    });
    return list;
  }, [comparison, only, around]);

  const total = comparison.blocks.filter((row) => row.type !== "same").length;
  const move = (by: number) => {
    const rows = root.current?.querySelectorAll<HTMLElement>("[data-change]:not([data-change='same'])");
    if (!rows || rows.length === 0) return;
    const next = (Math.max(current, by > 0 ? -1 : 0) + by + rows.length) % rows.length;
    setCurrent(next);
    reveal(rows[next], { at: 0.25, align: true, flash: true });
  };

  const look = lookProps({ scale, measure: "full", typeface, leading, indent, justify });
  const column = (block: Block | undefined, marks: MarkMap | undefined, side: "before" | "after" | "both", type: ComparedBlock["type"]) => (
    <div {...look} className="du-documents-prose du-documents-compare-cell" data-side={side} data-type={type}>
      {block && <MarksContext value={marks ?? noMarks}><BlockView block={block} /></MarksContext>}
    </div>
  );
  const names = { added: words.blockAdded, removed: words.blockRemoved, changed: words.blockChanged };
  const row = (item: ComparedBlock) => {
    const label = item.type === "same" ? undefined : `${names[item.type]}：${blockLabel((item.after ?? item.before) as Block)}`;
    return (
      <div key={item.key} className="du-documents-compare-row" data-change={item.type} role={label ? "group" : undefined} aria-label={label}>
        {shown === "side" ? (
          <>
            {column(item.before, item.type === "changed" ? marksFrom(item.beforeChanges, false) : undefined, "before", item.type)}
            {column(item.after, item.type === "changed" ? marksFrom(item.afterChanges, false) : undefined, "after", item.type)}
          </>
        ) : column(item.after ?? item.before, item.type === "changed" ? marksFrom(item.afterChanges, true) : undefined, "both", item.type)}
      </div>
    );
  };

  return (
    <section ref={outer} aria-label={words.compare} {...rest} className={cx("du-documents-compare", className)} data-layout={shown}>
      <header className="du-documents-compare-bar">
        <span className="du-documents-compare-summary" role="status">{total === 0 ? words.noChanges : words.changesSummary(comparison.added, comparison.removed, comparison.changed)}</span>
        {total > 0 && (
          <>
            <IconButton size="sm" icon="chevronUp" label={words.previousChange} onClick={() => move(-1)} />
            <IconButton size="sm" icon="chevronDown" label={words.nextChange} onClick={() => move(1)} />
          </>
        )}
        <span className="du-documents-compare-options">
          <IconButton size="sm" icon="filter" label={words.onlyChanges} pressed={only} disabled={total === 0} onClick={() => setOnly(!only)} />
          {!narrow && <Segments size="sm" label={words.layout} value={layout} onChange={setLayout} options={[{ value: "side", label: words.sideBySide }, { value: "inline", label: words.inline }]} />}
        </span>
      </header>
      {shown === "side" && <div className="du-documents-compare-heads"><span>{beforeLabel ?? words.before}</span><span>{afterLabel ?? words.after}</span></div>}
      <ArticleContext value={value}>
        <div className="du-documents-compare-body">
          {groups.map((group) => {
            const key = group.rows[0]?.key ?? "";
            if (group.type === "rows" || opened.has(key)) return group.rows.map(row);
            return (
              <button key={`fold-${key}`} type="button" className="du-documents-compare-fold" onClick={() => setOpened(new Set([...opened, key]))}>
                <Icon name="chevronUpDown" size="sm" />{words.unchanged(group.rows.length)}
              </button>
            );
          })}
        </div>
      </ArticleContext>
    </section>
  );
}

const noMarks: MarkMap = new Map();
