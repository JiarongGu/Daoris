import { isOutside, OutsidePicture } from "./OutsidePicture.tsx";
import { CheckInput } from "../../foundation/Check.tsx";
import { memo, use, useEffect, useRef, useState, type CSSProperties, type ReactNode, type RefObject } from "react";
import { flushSync } from "react-dom";
import { Button, CopyButton, IconButton, TextButton } from "../../foundation/Button.tsx";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { useLatest, useMergedRef } from "../../foundation/hooks.ts";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { leafId, plainText, type Align, type Block, type CalloutBlock, type CalloutTone, type CodeBlockData, type FigureBlock, type GridBlock, type HeadingBlock, type Inline, type ListBlock, type TableBlock, type ToggleBlock } from "@daoris/documents";
import { OPEN_EVENT } from "../core/dom.ts";
import { useDocumentWords } from "../words.tsx";
import { ArticleContext } from "./context.ts";
import { Leaf, useHasMarks, useMarkedText } from "./Inline.tsx";
import "./article.css";
import "./blocks.css";

/** 有人要看里面的某一段时展开。要同步画完，后面才量得到位置。 */
export function useOpenOnSeek(ref: RefObject<HTMLElement | null>, open: () => void): void {
  const latest = useLatest(open);
  useEffect(() => {
    const node = ref.current;
    if (!node) return;
    const listener = () => flushSync(() => { latest(); });
    node.addEventListener(OPEN_EVENT, listener);
    return () => node.removeEventListener(OPEN_EVENT, listener);
  }, [ref, latest]);
}

/* ---------- 代码 ---------- */

export interface DocumentCodeProps extends RootProps<HTMLElement> {
  text: string;
  language?: string | undefined;
  /** 文件名或说明，写在左上角。 */
  title?: string | undefined;
  /** 已着色的内容，文字须与 text 相同。 */
  children?: ReactNode;
  /** 标注与查找用的叶子编号。 */
  leaf?: string | undefined;
  lineNumbers?: boolean;
  /** 超过这么多行先收起，0 不收。 */
  maxLines?: number;
  unfinished?: boolean | undefined;
  /** 放在复制按钮前面，例如“运行”。 */
  actions?: ReactNode;
}

export function DocumentCode({ text, language, title, children, leaf, lineNumbers, maxLines = 28, unfinished, actions, className, style, ref }: DocumentCodeProps) {
  const words = useDocumentWords();
  const root = useRef<HTMLElement>(null);
  const outer = useMergedRef(root, ref);
  const [wrap, setWrap] = useState(false);
  const [open, setOpen] = useState(false);
  const count = text.split("\n").length;
  const folds = maxLines > 0 && count > maxLines + 6 && !unfinished;
  useOpenOnSeek(root, () => setOpen(true));
  return (
    <figure ref={outer} className={cx("du-documents-code", className)} data-wrap={wrap || undefined} data-folded={(folds && !open) || undefined} style={{ "--_lines": maxLines, ...style } as CSSProperties}>
      <figcaption data-du-skip="">
        <span className="du-documents-code-name" data-title={title ? "" : undefined}>{title ?? language ?? words.code}</span>
        {unfinished ? <span className="du-documents-code-writing"><Spinner size="xs" />{words.writing}</span> : null}
        <span className="du-documents-code-actions">
          {actions}
          <IconButton size="xs" icon="wrap" label={words.wrapLines} pressed={wrap} onClick={() => setWrap(!wrap)} />
          <CopyButton size="xs" value={text} label={words.copyCode} />
        </span>
      </figcaption>
      <pre tabIndex={0} aria-label={title ?? `${language ?? ""}${words.code}`}>
        {lineNumbers && !wrap && <span className="du-documents-code-lines" aria-hidden="true" data-du-skip="">{Array.from({ length: count }, (_, at) => at + 1).join("\n")}</span>}
        <code data-du-text={leaf} data-language={language}>{children ?? text}</code>
      </pre>
      {folds && (
        <div className="du-documents-code-more" data-du-skip="">
          <Button size="xs" variant="ghost" icon={open ? "chevronUp" : "chevronDown"} aria-expanded={open} onClick={() => {
            if (open) root.current?.scrollIntoView({ block: "nearest" });
            setOpen(!open);
          }}>{open ? words.showLess : words.showAllLines(count)}</Button>
        </div>
      )}
    </figure>
  );
}

function CodeView({ block }: { block: CodeBlockData }) {
  const { parts } = use(ArticleContext);
  const marked = useHasMarks(block.id);
  const text = useMarkedText(block.id, block.text);
  if (parts.code) return <>{parts.code(block)}</>;
  const coloured = marked ? undefined : parts.codeText?.(block.text, block.language);
  return <DocumentCode text={block.text} language={block.language} title={block.title} leaf={block.id} unfinished={block.unfinished}>{coloured ?? text}</DocumentCode>;
}

function MathView({ id, text }: { id: string; text: string }) {
  const { parts } = use(ArticleContext);
  const words = useDocumentWords();
  const marked = useMarkedText(id, text);
  const drawn = parts.math?.(text, true);
  return drawn === undefined
    ? <div className="du-documents-math" data-display="" role="math" aria-label={words.formula} tabIndex={0} data-du-text={id}>{marked}</div>
    : <div className="du-documents-math" data-display="" tabIndex={0} data-du-text={id}><span data-du-length={text.length} data-du-value={text}>{drawn}</span></div>;
}

/* ---------- 图 ---------- */

export interface FigureProps extends RootProps<HTMLElement> {
  src: string;
  alt: string;
  /** 知道尺寸就给，图来之前先占好位置。 */
  width?: number | undefined;
  height?: number | undefined;
  caption?: ReactNode;
  onOpen?: (() => void) | undefined;
}

export function Figure({ src, alt, width, height, caption, onOpen, className, style, ref }: FigureProps) {
  const words = useDocumentWords();
  const [attempt, setAttempt] = useState(0);
  const [settled, setSettled] = useState<{ key: string; state: "ready" | "failed" }>();
  const key = `${src}#${attempt}`;
  const state = settled?.key === key ? settled.state : "loading";
  const picture = (
    <img key={key} src={src} alt={alt} width={width} height={height} decoding="async" referrerPolicy="no-referrer"
      onLoad={() => setSettled({ key, state: "ready" })} onError={() => setSettled({ key, state: "failed" })} />
  );
  return (
    <figure style={style} ref={ref} className={cx("du-documents-figure", className)} data-state={state}>
      {state === "failed" ? (
        <div className="du-documents-figure-failed" role="img" aria-label={alt || words.imageFailed} style={{ aspectRatio: width && height ? `${width} / ${height}` : undefined }}>
          <Icon name="image" size="xl" />
          <span>{words.imageFailed}{alt && <small>{alt}</small>}</span>
          <TextButton onClick={() => setAttempt(attempt + 1)}>{words.imageRetry}</TextButton>
        </div>
      ) : onOpen && state === "ready"
        ? <button type="button" className="du-documents-figure-open" aria-label={words.openImage(alt)} onClick={onOpen}>{picture}<span aria-hidden="true"><Icon name="expand" size="md" /></span></button>
        : <div className="du-documents-figure-frame">{picture}</div>}
      {caption}
    </figure>
  );
}

function FigureView({ block }: { block: FigureBlock }) {
  const { parts, image, asks } = use(ArticleContext);
  const own = parts.figure?.(block);
  if (own !== undefined) return <>{own}</>;
  const figure = (
    <Figure src={block.src} alt={block.alt} width={block.width} height={block.height} onOpen={image && (() => image(block))}
      caption={block.caption && <Leaf as="figcaption" leaf={leafId.caption(block)} inlines={block.caption} />} />
  );
  return asks && isOutside(block.src) ? <OutsidePicture src={block.src} alt={block.alt} alone>{figure}</OutsidePicture> : figure;
}

/* ---------- 表格 ---------- */

const numeric = /^[+\-−]?\s*[¥$€£]?\s*\d[\d,.\s]*\s*(?:%|‰|[KMB]|万|亿)?$/u;

/** 没写对齐方式时，整列都是数就靠右。 */
function alignsOf(block: TableBlock): (Align | undefined)[] {
  return block.head.map((_, column) => {
    if (block.align[column]) return block.align[column];
    const texts = block.rows.map((row) => plainText(row[column] ?? []).trim()).filter((text) => text && text !== "—" && text !== "-");
    return texts.length > 0 && texts.every((text) => numeric.test(text)) ? "right" : undefined;
  });
}

/** 表格自己横向滚动，还有内容的那一边有一道影子。 */
function TableFrame({ label, children }: { label?: string | undefined; children: ReactNode }) {
  const words = useDocumentWords();
  const scroll = useRef<HTMLDivElement>(null);
  const [edge, setEdge] = useState({ before: false, after: false });
  useEffect(() => {
    const node = scroll.current;
    if (!node) return;
    const measure = () => {
      const before = node.scrollLeft > 1;
      const after = node.scrollLeft + node.clientWidth < node.scrollWidth - 1;
      setEdge((old) => (old.before === before && old.after === after ? old : { before, after }));
    };
    const observer = new ResizeObserver(measure);
    observer.observe(node);
    if (node.firstElementChild) observer.observe(node.firstElementChild);
    node.addEventListener("scroll", measure, { passive: true });
    return () => { observer.disconnect(); node.removeEventListener("scroll", measure); };
  }, []);
  const wide = edge.before || edge.after;
  return (
    <div className="du-documents-table" data-before={edge.before || undefined} data-after={edge.after || undefined}>
      <div ref={scroll} className="du-documents-table-scroll" {...(wide ? { tabIndex: 0, role: "region", "aria-label": label ?? words.tableScroll } : {})}>{children}</div>
    </div>
  );
}

function TableView({ block }: { block: TableBlock }) {
  const { parts } = use(ArticleContext);
  if (parts.table) return <>{parts.table(block)}</>;
  const aligns = alignsOf(block);
  return (
    <TableFrame label={block.caption && plainText(block.caption)}>
        <table>
          {block.caption && <Leaf as="caption" leaf={leafId.caption(block)} inlines={block.caption} />}
          <thead><tr>{block.head.map((cell, column) => <Leaf key={column} as="th" leaf={leafId.cell(block, -1, column)} inlines={cell} data-align={aligns[column]} />)}</tr></thead>
          {block.rows.length > 0 && (
            <tbody>{block.rows.map((row, at) => <tr key={at}>{row.map((cell, column) => <Leaf key={column} as="td" leaf={leafId.cell(block, at, column)} inlines={cell} data-align={aligns[column]} />)}</tr>)}</tbody>
          )}
        </table>
    </TableFrame>
  );
}

function GridView({ block }: { block: GridBlock }) {
  const { parts } = use(ArticleContext);
  if (parts.grid) return <>{parts.grid(block)}</>;
  return (
    <TableFrame>
      <table>
        <tbody>{block.rows.map((row, at) => (
          <tr key={at}>{row.map(({ children, wide, tall }, column) => {
            const Cell = at < block.head ? "th" : "td";
            return <Cell key={column} colSpan={wide} rowSpan={tall}><Blocks blocks={children} /></Cell>;
          })}</tr>
        ))}</tbody>
      </table>
    </TableFrame>
  );
}

/* ---------- 提示与折叠 ---------- */

const calloutIcons: Record<CalloutTone, IconName> = { note: "info", tip: "bulb", important: "flag", warning: "warning", caution: "alert" };

function CalloutView({ block }: { block: CalloutBlock }) {
  const words = useDocumentWords();
  const root = useRef<HTMLElement>(null);
  const [open, setOpen] = useState(block.fold !== "closed");
  useOpenOnSeek(root, () => setOpen(true));
  const name = words.callout[block.tone];
  const title = block.title
    ? <Leaf as="span" className="du-documents-callout-title" leaf={leafId.title(block)} inlines={block.title} />
    : <span className="du-documents-callout-title" data-du-skip="">{name}</span>;
  const head = <><Icon name={calloutIcons[block.tone]} size="md" />{title}</>;
  return (
    <aside ref={root} role="note" aria-label={block.title ? `${name}：${plainText(block.title)}` : name} className="du-documents-callout" data-tone={block.tone}>
      {block.fold
        ? <button type="button" className="du-documents-callout-head" aria-expanded={open} onClick={() => setOpen(!open)}>{head}<Icon name="chevronRight" size="md" className="du-documents-turn" /></button>
        : <div className="du-documents-callout-head">{head}</div>}
      {block.children.length > 0 && <div className="du-documents-callout-body" hidden={!open}><Blocks blocks={block.children} /></div>}
    </aside>
  );
}

function ToggleView({ block }: { block: ToggleBlock }) {
  const root = useRef<HTMLDetailsElement>(null);
  const [open, setOpen] = useState(block.open ?? false);
  useOpenOnSeek(root, () => setOpen(true));
  return (
    <details ref={root} className="du-documents-toggle" open={open} onToggle={(event) => { if (event.target === event.currentTarget) setOpen(event.currentTarget.open); }}>
      <summary><Icon name="chevronRight" size="md" className="du-documents-turn" /><Leaf as="span" leaf={leafId.title(block)} inlines={block.summary} /></summary>
      <div className="du-documents-toggle-body"><Blocks blocks={block.children} /></div>
    </details>
  );
}

/* ---------- 其余 ---------- */

function HeadingView({ block }: { block: HeadingBlock }) {
  const words = useDocumentWords();
  const { prefix, headingShift, headingLink, numbers } = use(ArticleContext);
  const level = Math.min(6, Math.max(1, block.level + headingShift));
  const text = plainText(block.children);
  const number = numbers.get(block.id);
  return (
    <Leaf as={`h${level}` as "h1"} id={prefix + block.id} leaf={block.id} inlines={block.children} data-level={block.level}
      before={number && <span className="du-documents-heading-number" data-du-skip="">{number}</span>}
      after={headingLink && (
        <span className="du-documents-heading-link" data-du-skip="">
          <IconButton size="xs" icon="link" label={words.linkHeading(text)} hint={false} onClick={() => headingLink({ id: block.id, text })} />
        </span>
      )} />
  );
}

const firstText = (blocks: readonly Block[]): string => {
  const first: Inline[] | undefined = blocks.find((block) => block.type === "paragraph" || block.type === "heading")?.children as Inline[] | undefined;
  return first ? plainText(first) : "";
};

function ListView({ block }: { block: ListBlock }) {
  const words = useDocumentWords();
  const { task } = use(ArticleContext);
  const tasks = block.items.some((item) => item.checked !== undefined);
  const items = block.items.map((item) => (
    <li key={item.id} data-task={item.checked === undefined ? undefined : item.checked ? "done" : "open"}>
      {item.checked !== undefined && (
        <CheckInput className="du-documents-task" data-du-skip="" checked={item.checked} disabled={!task} aria-label={words.task(firstText(item.children))}
          onChange={(on) => task?.(item.id, on)} />
      )}
      <Blocks blocks={item.children} />
    </li>
  ));
  const shared = { "data-loose": block.loose || undefined, "data-tasks": tasks || undefined };
  return block.ordered ? <ol {...shared} start={block.start}>{items}</ol> : <ul {...shared}>{items}</ul>;
}

/** 一块内容。块对象没变就不重画，长文里只动变了的那一段。 */
export const BlockView = memo(function BlockView({ block }: { block: Block }): ReactNode {
  const { parts } = use(ArticleContext);
  const words = useDocumentWords();
  switch (block.type) {
    case "heading": return <HeadingView block={block} />;
    case "paragraph": return <Leaf as="p" leaf={block.id} inlines={block.children} data-align={block.align} />;
    case "list": return <ListView block={block} />;
    case "quote": return (
      <blockquote>
        <Blocks blocks={block.children} />
        {block.source && <Leaf as="footer" leaf={leafId.source(block)} inlines={block.source} />}
      </blockquote>
    );
    case "callout": return <CalloutView block={block} />;
    case "code": return <CodeView block={block} />;
    case "table": return <TableView block={block} />;
    case "grid": return <GridView block={block} />;
    case "figure": return <FigureView block={block} />;
    case "toggle": return <ToggleView block={block} />;
    case "math": return <MathView id={block.id} text={block.text} />;
    case "rule": return <hr />;
    case "custom": {
      const drawn = parts.custom?.(block);
      return drawn === undefined ? <p className="du-documents-unsupported" role="note">{words.unsupportedBlock(block.name)}</p> : <>{drawn}</>;
    }
  }
});

/** 一串内容。自己画某种内容时，用它放里面的段落。 */
export function Blocks({ blocks }: { blocks: readonly Block[] }) {
  return <>{blocks.map((block) => <BlockView key={block.id} block={block} />)}</>;
}
