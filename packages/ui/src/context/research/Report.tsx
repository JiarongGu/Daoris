import { Fragment, useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { Empty } from "../../foundation/Empty.tsx";
import { Badge } from "../../foundation/Status.tsx";
import { Button, CopyButton, IconButton } from "../../foundation/Button.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import { duration } from "../core/time.ts";
import type { Awaitable } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { Meta } from "../parts/Basics.tsx";
import { Floating } from "../parts/Floating.tsx";
import { ClaimList, ResearchSourceList, SourceMark } from "./Sources.tsx";
import { numberSources, reportMarkdown, type Report, type ReportBlock, type ReportClaim, type ReportRun, type ResearchSource } from "./types.ts";
import "../parts/parts.css";
import "../projects/projects.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Segments } from "../../foundation/Segments.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import "./research.css";

export interface ResearchCitationProps extends RootProps<HTMLSpanElement> {
  /** 一处可以有几个来源，number 是正文里的编号。同一个来源的几句原话合在一个编号下。 */
  items: readonly { source?: ResearchSource; number: number; quoteId?: string }[];
  onOpen?: (source: ResearchSource) => void;
  /** 到来源列表里看这一条。 */
  onLocate?: (source: ResearchSource) => void;
}

/** 正文里的引用。停一下就看到原文是怎么说的；点开后可以留住，几个来源左右翻。 */
export function ResearchCitation({ items: given, onOpen, onLocate, className, style, ref }: ResearchCitationProps) {
  const { report: w, sources: s } = useContextWords();
  const items = [...new Map(given.map((item) => [item.number, item])).values()].map((item) => {
    const picked = given.filter((each) => each.number === item.number).map((each) => each.quoteId);
    return { ...item, quotes: item.source?.quotes?.filter((quote) => picked.includes(undefined) || picked.includes(quote.id)) ?? [] };
  });
  const [open, setOpen] = useState<"hover" | "held">();
  const [at, setAt] = useState(0);
  const anchor = useRef<HTMLButtonElement>(null);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  useEffect(() => () => clearTimeout(timer.current), []);
  const later = (next: "hover" | undefined, wait: number) => { clearTimeout(timer.current); timer.current = setTimeout(() => setOpen((now) => (now === "held" ? now : next)), wait); };
  const now = items[Math.min(at, items.length - 1)];
  if (!now) return null;
  const { source, quotes } = now;
  const step = (by: number) => setAt((Math.min(at, items.length - 1) + by + items.length) % items.length);
  return (
    <span style={style} ref={ref} className={cx("du-context-cite-box", className)}>
      <button ref={anchor} type="button" className="du-context-cite" aria-haspopup="dialog" aria-expanded={open !== undefined} aria-label={items.map((item) => w.cite(item.number, item.source?.title ?? w.missing)).join("；")}
        onPointerEnter={(event) => { if (event.pointerType !== "touch") later("hover", 260); }} onPointerLeave={() => later(undefined, 180)}
        onClick={() => { clearTimeout(timer.current); setOpen(open === "held" ? undefined : "held"); }}>
        {items.map((item, index) => <Fragment key={item.number}>{index > 0 && <i aria-hidden="true" />}{item.number}</Fragment>)}
      </button>
      {open && (
        <Floating key={open} detached anchor={anchor} side="bottom" align="center" label={source?.title ?? w.missing} takeFocus={open === "held"} onClose={() => setOpen(undefined)} className="du-context-cite-card" onPointerEnter={() => clearTimeout(timer.current)} onPointerLeave={() => later(undefined, 180)}>
          <div onKeyDown={(event) => { if (items.length > 1 && (event.key === "ArrowLeft" || event.key === "ArrowRight")) { event.preventDefault(); step(event.key === "ArrowLeft" ? -1 : 1); } }}>
            {source ? (
              <>
                <div className="du-context-row"><SourceMark source={source} /><span className="du-context-faint du-context-small du-context-clip du-context-grow">{source.site ?? s.kinds[source.kind]}</span>{source.trust && source.trust !== "secondary" && <Badge tone={source.trust === "primary" ? "success" : "warning"}>{s.trust[source.trust]}</Badge>}</div>
                <p className="du-context-strong">{source.title}</p>
                {quotes.length > 0 ? quotes.slice(0, 3).map((quote) => <blockquote key={quote.id} className="du-context-quote">{quote.text}{quote.locator && <span className="du-context-faint du-context-block">{quote.locator}</span>}</blockquote>) : <p className="du-context-note">{w.noQuote}</p>}
                <Meta>{source.author && <span>{source.author}</span>}{source.publishedAt !== undefined && <Timestamp at={source.publishedAt} prefix={`${s.published} `} />}</Meta>
              </>
            ) : <p className="du-context-note">{w.missing}</p>}
            <div className="du-context-row">
              {items.length > 1 && <><IconButton size="xs" icon="chevronLeft" label={w.previous} onClick={() => step(-1)} /><span className="du-context-count">{Math.min(at, items.length - 1) + 1} / {items.length}</span><IconButton size="xs" icon="chevronRight" label={w.next} onClick={() => step(1)} /></>}
              <span className="du-context-grow" />
              {source && onLocate && <Button size="xs" variant="ghost" onClick={() => { setOpen(undefined); onLocate(source); }}>{w.inList}</Button>}
              {source && onOpen && (source.url || source.kind !== "web") && <Button size="xs" end="external" onClick={() => onOpen(source)}>{w.openSource}</Button>}
            </div>
          </div>
        </Floating>
      )}
    </span>
  );
}

export interface ResearchReportProps extends RootProps {
  report: Report;
  sources: readonly ResearchSource[];
  claims?: readonly ReportClaim[];
  /** 还在写。内容会一段段加上来。 */
  writing?: boolean;
  onOpenSource?: (source: ResearchSource) => void;
  onExcludeSource?: (source: ResearchSource, excluded: boolean) => Awaitable;
  onRecheck?: (claim: ReportClaim) => Awaitable;
  /** 存进项目知识。 */
  onKeep?: (markdown: string) => Awaitable;
  kept?: boolean;
  /** 可以导出的格式。Markdown 已经转好，其余由宿主处理。 */
  exports?: readonly { id: string; label: string }[];
  onExport?: (format: string, markdown: string) => Awaitable;
  onContinue?: () => void;
  /** 正文之后，例如继续追问的输入框。 */
  children?: ReactNode;
}

/** 研究报告。每个说法后面都有编号，指过去看原话，点过去看来源；旁边是目录、全部来源和逐条核对。 */
export function ResearchReport({ report, sources, claims, writing, onOpenSource, onExcludeSource, onRecheck, onKeep, kept, exports = [], onExport, onContinue, children, className, style, ref }: ResearchReportProps) {
  const { report: w } = useContextWords();
  const [side, setSide] = useState<"contents" | "sources" | "claims">("contents");
  const [lit, setLit] = useState<string>();
  const [here, setHere] = useState<string>();
  const root = useRef<HTMLDivElement>(null);
  const aside = useRef<HTMLElement>(null);
  const task = useTask();
  const { numbers, counts } = useMemo(() => numberSources(report), [report]);
  const known = useMemo(() => new Map(sources.map((source) => [source.id, source])), [sources]);
  const headings = report.blocks.filter((block) => block.kind === "heading");
  const markdown = () => reportMarkdown(report, sources);

  // 目录跟着读到的地方走
  const ids = headings.map((block) => block.id).join("\n");
  useEffect(() => {
    const body = root.current;
    if (!body || !ids) return;
    const seen = new Set<string>();
    const watch = new IntersectionObserver((entries) => {
      for (const entry of entries) { const block = (entry.target as HTMLElement).dataset.block!; if (entry.isIntersecting) seen.add(block); else seen.delete(block); }
      const first = ids.split("\n").find((each) => seen.has(each));
      if (first) setHere(first);
    }, { rootMargin: "0px 0px -60% 0px" });
    body.querySelectorAll("[data-heading]").forEach((node) => watch.observe(node));
    return () => watch.disconnect();
  }, [ids]);

  const locate = useCallback((source: ResearchSource) => {
    setSide("sources");
    setLit(source.id);
    requestAnimationFrame(() => requestAnimationFrame(() => {
      const row = aside.current?.querySelector<HTMLElement>(`[data-source="${CSS.escape(source.id)}"]`);
      row?.scrollIntoView({ block: "nearest", behavior: "smooth" });
      row?.querySelector<HTMLElement>("button, a")?.focus({ preventScroll: true });
    }));
  }, []);
  const jump = (block: string) => {
    const node = root.current?.querySelector<HTMLElement>(`[data-block="${CSS.escape(block)}"]`);
    node?.scrollIntoView({ block: "start", behavior: "smooth" });
    node?.focus({ preventScroll: true });
    setHere(block);
  };
  const say = (runs: readonly ReportRun[]) => runs.map((run, at) => typeof run === "string" ? <Fragment key={at}>{run}</Fragment>
    : "strong" in run ? <strong key={at}>{run.strong}</strong> : "em" in run ? <em key={at}>{run.em}</em> : "code" in run ? <code key={at}>{run.code}</code>
      : <ResearchCitation key={at} onOpen={onOpenSource} onLocate={locate} items={run.cite.map((each) => ({ source: known.get(each.source), number: numbers.get(each.source) ?? 0, quoteId: each.quote }))} />);
  const draw = (block: ReportBlock) => {
    const mark = { "data-block": block.id, tabIndex: -1 };
    switch (block.kind) {
      case "heading": return block.level === 2 ? <h2 key={block.id} {...mark} data-heading>{block.text}</h2> : <h3 key={block.id} {...mark} data-heading>{block.text}</h3>;
      case "list": { const List = block.ordered ? "ol" : "ul"; return <List key={block.id} {...mark}>{block.items.map((item, at) => <li key={at}>{say(item)}</li>)}</List>; }
      case "quote": return <blockquote key={block.id} {...mark}>{say(block.runs)}</blockquote>;
      case "note": return <div key={block.id} {...mark}><Callout size="sm" tone={block.tone ?? "info"}>{say(block.runs)}</Callout></div>;
      case "table": return <div key={block.id} {...mark} tabIndex={0} role="region" aria-label={block.caption} className="du-context-report-table"><table>{block.caption && <caption>{block.caption}</caption>}<thead><tr>{block.head.map((cell) => <th key={cell} scope="col">{cell}</th>)}</tr></thead><tbody>{block.rows.map((row, at) => <tr key={at}>{row.map((cell, index) => <td key={index}>{say(cell)}</td>)}</tr>)}</tbody></table></div>;
      default: return <p key={block.id} {...mark}>{say(block.runs)}</p>;
    }
  };
  const sides = [headings.length > 1 && { value: "contents" as const, label: w.contents }, { value: "sources" as const, label: w.sources, count: numbers.size }, claims && { value: "claims" as const, label: w.claims, count: claims.filter((claim) => claim.status === "disputed" || claim.status === "unsupported").length || undefined }].filter((each) => each !== false && each !== undefined);
  const shown = sides.some((each) => each.value === side) ? side : "sources";
  return (
    <div style={style} ref={ref} className={cx("du-context", "du-context-report", className)}>
      <div className="du-context-report-frame">
        <article ref={root} aria-busy={writing || undefined} aria-label={report.title}>
          <header>
            <h1>{report.title}</h1>
            <Meta><span>{w.cites(numbers.size)}</span>{report.took !== undefined && <span>{w.made(duration(report.took))}</span>}{report.finishedAt !== undefined && <Timestamp at={report.finishedAt} />}</Meta>
            <div className="du-context-actions">
              <CopyButton size="sm" variant="outline" value={markdown}>{w.copy}</CopyButton>
              {onKeep && <Button size="sm" icon={kept ? "check" : "book"} disabled={kept || writing} action={() => task.run(() => onKeep(markdown()))}>{kept ? w.kept : w.keep}</Button>}
              {onExport && exports.length > 0 && <MenuButton label={w.export} icon="download" variant="outline" align="start" disabled={writing} entries={exports.map((each) => ({ id: each.id, label: each.label, onSelect: () => void task.run(() => onExport(each.id, markdown())) }))}>{w.export}</MenuButton>}
              {onContinue && <Button size="sm" variant="ghost" icon="search" onClick={onContinue}>{w.again}</Button>}
            </div>
            {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
          </header>
          {report.summary && <p className="du-context-report-lead">{say(report.summary)}</p>}
          {report.blocks.length === 0 && !writing ? <Empty art={<Icon name="fileText" size="xl" />} title={w.empty} /> : report.blocks.map(draw)}
          {writing && <p role="status" className="du-context-writing">{w.writing}<i /><i /><i /></p>}
          {children}
        </article>
        <aside ref={aside}>
          {sides.length > 1 && <Segments label={w.contents} value={shown} onChange={setSide} options={sides} />}
          {shown === "contents" && <nav aria-label={w.contents}><ul>{headings.map((block) => <li key={block.id} data-level={block.level}><button type="button" aria-current={here === block.id ? "location" : undefined} onClick={() => jump(block.id)}>{block.text}</button></li>)}</ul></nav>}
          {shown === "sources" && <ResearchSourceList sources={sources} numbers={numbers} counts={counts} litId={lit} onOpen={onOpenSource} onExclude={onExcludeSource} />}
          {shown === "claims" && claims && <ClaimList claims={claims} sources={sources} numbers={numbers} onOpenSource={locate} onShow={(claim) => jump(claim.block!)} onRecheck={onRecheck} />}
        </aside>
      </div>
    </div>
  );
}
