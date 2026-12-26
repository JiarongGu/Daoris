import { useWords } from "../../foundation/words.tsx";
import { use, useId, useRef, useState, type HTMLAttributes, type ReactNode } from "react";
import { IconButton, TextButton } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { cx, hueOf, initials, type RootProps } from "../../foundation/utils.ts";
import type { Footnote } from "@daoris/documents";
import type { Source } from "../core/model.ts";
import { useHoverCard } from "../parts/hover-card.ts";
import { Popup } from "../parts/Popup.tsx";
import { useDocumentWords } from "../words.tsx";
import { Blocks } from "./Blocks.tsx";
import { ArticleContext, type CitationStyle } from "./context.ts";
import "./notes.css";
import "../pages/paged-article.css";

/* ---------- 脚注 ---------- */

/** 正文里的注号。停一停看注文，按下留住。 */
export function NoteReference({ id }: { id: string }) {
  const words = useDocumentWords();
  const { notes, toNote } = use(ArticleContext);
  const button = useRef<HTMLButtonElement>(null);
  const card = useHoverCard();
  const popup = useId();
  const entry = notes.get(id);
  const number = entry?.number ?? 0;
  return (
    <sup className="du-documents-note" data-du-skip="">
      <button ref={button} type="button" data-du-note={id} aria-label={words.footnote(number)} aria-expanded={card.state !== "closed"} aria-controls={card.state === "closed" ? undefined : popup} {...card.trigger}>
        {number || "?"}
      </button>
      {card.state !== "closed" && (
        <Popup key={card.state} id={popup} role="dialog" aria-label={words.footnote(number)} anchor={button.current} side="top" align="center" onClose={card.close} takeFocus={card.state === "pinned"} className="du-documents-note-card" {...card.card}>
          <div className="du-documents-prose du-documents-note-text">
            {entry?.note ? <Blocks blocks={entry.note.children} /> : <p>{words.footnoteMissing}</p>}
          </div>
          {entry?.note && (
            <TextButton end="arrowDown" onClick={() => { card.close(); toNote(id, button.current); }}>
              {words.toFootnotes}</TextButton>
          )}
        </Popup>
      )}
    </sup>
  );
}

export interface FootnotesProps extends HTMLAttributes<HTMLElement> {
  notes: readonly Footnote[];
}

/** 文末的脚注。每条末尾能回到正文里引它的地方。 */
export function Footnotes({ notes, className, ...rest }: FootnotesProps) {
  const words = useDocumentWords();
  const { prefix, toReference, notes: known } = use(ArticleContext);
  if (notes.length === 0) return null;
  return (
    <section aria-label={words.footnotes} {...rest} className={cx("du-documents-footnotes", className)}>
      <h2 className="du-documents-section-label" data-du-skip="">{words.footnotes}</h2>
      <ol>
        {notes.map((note, at) => {
          const number = known.get(note.id)?.number ?? at + 1;
          return (
            <li key={note.id} id={`${prefix}note-${note.id}`} data-number={number}>
              <div className="du-documents-footnote-body"><Blocks blocks={note.children} /></div>
              <IconButton size="xs" icon="undo" label={`${words.backToText}（${words.footnote(number)}）`} hint={words.backToText} onClick={() => toReference(note.id)} />
            </li>
          );
        })}
      </ol>
    </section>
  );
}

/* ---------- 参考资料 ---------- */

export const siteOf = (source: Source): string => {
  if (source.origin) return source.origin;
  if (!source.href) return "";
  try { return new URL(source.href).hostname.replace(/^www\./u, ""); } catch { return source.href; }
};

function SourceIcon({ source }: { source: Source }) {
  const [broken, setBroken] = useState(false);
  const site = siteOf(source) || source.title;
  if (source.icon && !broken) return <img className="du-documents-source-icon" src={source.icon} alt="" onError={() => setBroken(true)} />;
  const hue = hueOf(site);
  return <span className="du-documents-source-icon" aria-hidden="true" style={{ color: `var(--du-hue-${hue})`, backgroundColor: `var(--du-hue-${hue}-soft)` }}>{initials(site)}</span>;
}

export interface SourceCardProps extends Omit<HTMLAttributes<HTMLElement>, "onSelect">, Pick<RootProps<HTMLElement>, "ref"> {
  source: Source;
  number?: number;
  /** 打开资料。不给就是普通链接。 */
  onOpen?: ((source: Source) => void) | undefined;
  /** 摘录最多几行，0 不限。 */
  lines?: number;
}

/** 一份资料：出处、标题、被引用的话。 */
export function SourceCard({ source, number, onOpen, lines = 4, className, ref, ...rest }: SourceCardProps) {
  const { list: listed } = useWords();
  const words = useDocumentWords();
  const detail = [listed(source.authors ?? []), source.date].filter(Boolean).join(" · ");
  const title = <>{source.title}{source.href && <Icon name="external" size="sm" />}</>;
  return (
    <article ref={ref} {...rest} className={cx("du-documents-source", className)}>
      <div className="du-documents-source-site">
        <SourceIcon source={source} />
        <span>{siteOf(source)}</span>
        {number !== undefined && <span className="du-documents-source-number">{number}</span>}
      </div>
      {source.href
        ? <a className="du-documents-source-title" href={source.href} target="_blank" rel="noreferrer" title={words.openSource}
            onClick={(event) => { if (onOpen) { event.preventDefault(); onOpen(source); } }}>{title}</a>
        : onOpen
          ? <button type="button" className="du-documents-source-title" onClick={() => onOpen(source)}>{title}</button>
          : <span className="du-documents-source-title">{title}</span>}
      {detail && <div className="du-documents-source-detail">{detail}</div>}
      {source.excerpt && <blockquote className="du-documents-source-excerpt" style={lines > 0 ? { WebkitLineClamp: lines } : { display: "block" }}>{source.excerpt}</blockquote>}
    </article>
  );
}

export interface CitationProps extends RootProps<HTMLSpanElement> {
  sources: readonly Source[];
  /** 与 sources 对应的序号。 */
  numbers?: readonly number[];
  variant?: CitationStyle;
  /** 没找到的资料编号，如实说明而不是悄悄略过。 */
  missing?: readonly string[];
  onOpen?: ((source: Source) => void) | undefined;
}

/** 文字后面的引用标。几份资料合在一枚里，卡片里左右翻看。 */
export function Citation({ sources, numbers, variant = "number", missing = [], onOpen, className, style, ref }: CitationProps) {
  const { list: listed } = useWords();
  const words = useDocumentWords();
  const button = useRef<HTMLButtonElement>(null);
  const card = useHoverCard();
  const popup = useId();
  const [turned, turn] = useState(0);
  const total = sources.length;
  const at = Math.min(turned, Math.max(0, total - 1));
  const source = sources[at];
  const names = listed(sources.map((item) => item.title)) || listed(missing);
  const shown: ReactNode = variant === "name" && sources[0]
    ? <><span className="du-documents-citation-name">{siteOf(sources[0]) || sources[0].title}</span>{total > 1 && <span className="du-documents-citation-more">+{total - 1}</span>}</>
    : numbers && numbers.length > 0 ? ranges(numbers) : "?";
  const move = (by: number) => turn((at + by + total) % total);
  return (
    <span style={style} ref={ref} className={cx("du-documents-citation", className)} data-du-skip="" data-variant={variant} data-missing={total === 0 || undefined}>
      <button ref={button} type="button" aria-label={words.citation(names)} aria-expanded={card.state !== "closed"} aria-controls={card.state === "closed" ? undefined : popup} {...card.trigger}>{shown}</button>
      {card.state !== "closed" && (
        <Popup key={card.state} id={popup} role="dialog" aria-label={words.citation(names)} anchor={button.current} side="top" align="center" onClose={card.close} takeFocus={card.state === "pinned"} className="du-documents-citation-card" {...card.card}
          onKeyDown={(event) => {
            if (total < 2 || (event.key !== "ArrowLeft" && event.key !== "ArrowRight")) return;
            event.preventDefault();
            move(event.key === "ArrowRight" ? 1 : -1);
          }}>
          {total > 1 && (
            <header className="du-documents-citation-pager">
              <IconButton size="xs" icon="chevronLeft" label={words.previousSource} hint={false} onClick={() => move(-1)} />
              <span aria-live="polite">{words.position(at + 1, total)}</span>
              <IconButton size="xs" icon="chevronRight" label={words.nextSource} hint={false} onClick={() => move(1)} />
            </header>
          )}
          {source ? <SourceCard source={source} number={numbers?.[at]} onOpen={onOpen} /> : <p className="du-documents-citation-missing">{words.sourceMissing}<code>{missing.join(", ")}</code></p>}
        </Popup>
      )}
    </span>
  );
}

/** 连着的序号并成一段：1、2、3 写成 1–3。 */
function ranges(numbers: readonly number[]): string {
  const sorted = [...new Set(numbers)].sort((a, b) => a - b);
  const parts: string[] = [];
  for (let at = 0; at < sorted.length; at += 1) {
    const start = sorted[at];
    while (sorted[at + 1] === sorted[at] + 1) at += 1;
    parts.push(sorted[at] - start >= 2 ? `${start}–${sorted[at]}` : sorted[at] === start ? `${start}` : `${start}, ${sorted[at]}`);
  }
  return parts.join(", ");
}

/** 正文里的引用，按编号从文章的资料里取。 */
export function CitationMark({ ids }: { ids: readonly string[] }) {
  const { sources, citeNumbers, citations } = use(ArticleContext);
  const known = ids.filter((id) => sources.has(id));
  return (
    <Citation
      sources={known.map((id) => sources.get(id) as Source)}
      numbers={(known.length > 0 ? known : ids).map((id) => citeNumbers.get(id) ?? 0)}
      missing={ids.filter((id) => !sources.has(id))}
      variant={citations}
    />
  );
}

export interface SourceListProps extends Omit<HTMLAttributes<HTMLElement>, "title" | "onSelect">, Pick<RootProps<HTMLElement>, "ref"> {
  sources: readonly Source[];
  /** 序号从几开始，或每份各自的序号。 */
  numbers?: readonly number[];
  title?: ReactNode;
  onOpen?: (source: Source) => void;
  /** list 逐条列出；strip 横着排成一行，放在回答末尾。 */
  layout?: "list" | "strip";
}

export function SourceList({ sources, numbers, title, onOpen, layout = "list", className, ref, ...rest }: SourceListProps) {
  const words = useDocumentWords();
  if (sources.length === 0) return null;
  return (
    <section ref={ref} aria-label={typeof title === "string" ? title : words.sources} {...rest} className={cx("du-documents-sources", className)} data-layout={layout}>
      {title !== null && <h2 className="du-documents-section-label">{title ?? words.sources}<span>{sources.length}</span></h2>}
      <ol tabIndex={layout === "strip" ? 0 : undefined}>
        {sources.map((source, at) => <li key={source.id}><SourceCard source={source} number={numbers?.[at] ?? at + 1} onOpen={onOpen} lines={layout === "strip" ? 2 : 3} /></li>)}
      </ol>
    </section>
  );
}
