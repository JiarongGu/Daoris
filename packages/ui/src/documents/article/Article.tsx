import { useDeferredValue, useId, useMemo, useRef, useState, type CSSProperties, type HTMLAttributes, type KeyboardEvent, type MouseEvent, type PointerEvent, type ReactNode, type Ref } from "react";
import { useLatest } from "../../foundation/hooks.ts";
import { cx, mergeRefs, type RootProps } from "../../foundation/utils.ts";
import { indexContent, indexElement, leafElement, rangeOf, resolveAnchor } from "../core/anchor.ts";
import type { ResolvedAnchor, TextAnchor } from "../core/anchor.ts";
import { reveal, type RevealOptions } from "../core/dom.ts";
import { contentOf, parseMarkdown, type Block, type DocumentContent, type FigureBlock, type Footnote, type MarkdownOptions } from "@daoris/documents";
import { outlineOf, referencesOf, reuse, type OutlineItem, type Source } from "../core/model.ts";
import type { Annotation, Revision } from "../core/people.ts";
import { applyRevisions, kindOfRevision } from "../core/revise.ts";
import { useDocumentWords, type DocumentWords } from "../words.tsx";
import { Blocks } from "./Blocks.tsx";
import { ArticleContext, MarksContext, type ArticleParts, type ArticleValue, type CitationStyle, type LeafMark, type MarkMap } from "./context.ts";
import { Footnotes, SourceList } from "./Notes.tsx";
import "./article.css";

/* ---------- 版式 ---------- */

export type Measure = "narrow" | "normal" | "wide" | "full";
export type Typeface = "sans" | "serif";
export type Leading = "tight" | "normal" | "loose";

export interface ArticleLook {
  /** 字号的倍数，1 是正文 16 像素。 */
  scale?: number | undefined;
  /** 一行多长。normal 约四十个汉字。 */
  measure?: Measure | undefined;
  typeface?: Typeface | undefined;
  leading?: Leading | undefined;
  /** 段首空两格，段间不再空行。 */
  indent?: boolean | undefined;
  justify?: boolean | undefined;
  /** 标题多大。shifted 跟着降过的级别变小，适合夹在话里；own 按文档自己的级别，适合单独打开的一篇。 */
  titles?: "shifted" | "own" | undefined;
}

export function lookProps({ scale, measure = "normal", typeface = "sans", leading = "normal", indent, justify, titles }: ArticleLook) {
  return {
    "data-measure": measure,
    "data-typeface": typeface,
    "data-leading": leading,
    "data-indent": indent || undefined,
    "data-justify": justify || undefined,
    "data-titles": titles === "own" ? titles : undefined,
    style: scale === undefined ? undefined : ({ "--_zoom": scale } as CSSProperties),
  };
}

export interface ProseProps extends HTMLAttributes<HTMLDivElement>, ArticleLook, Pick<RootProps, "ref"> {
  children: ReactNode;
}

/** 只要排版、内容自己写成标签时用它。 */
export function Prose({ scale, measure = "full", typeface, leading, indent, justify, titles, className, style, children, ref, ...rest }: ProseProps) {
  const look = lookProps({ scale, measure, typeface, leading, indent, justify, titles });
  return <div ref={ref} {...rest} {...look} style={{ ...look.style, ...style }} className={cx("du-documents-prose", className)}>{children}</div>;
}

/* ---------- 标注落在哪里 ---------- */

/** 每条标注、建议现在对应哪一段。原文改得找不到的不在结果里。 */
export function placeMarks(content: DocumentContent | readonly Block[], marks: readonly { id: string; anchor?: TextAnchor | undefined }[]): Map<string, ResolvedAnchor> {
  const places = new Map<string, ResolvedAnchor>();
  if (marks.length === 0) return places;
  const index = indexContent(content);
  for (const mark of marks) {
    const place = mark.anchor && resolveAnchor(index, mark.anchor);
    if (place) places.set(mark.id, place);
  }
  return places;
}

export type RevisionView = "marks" | "original" | "final";

/** 按显示方式算出该画的内容：已接受的改进去，改后视图把待定的也改进去。 */
export function contentInView(content: DocumentContent | readonly Block[], revisions: readonly Revision[] | undefined, view: RevisionView): DocumentContent {
  if (!revisions || revisions.length === 0 || view === "original") return contentOf(content);
  return applyRevisions(content, revisions, (revision) => revision.state === "accepted" || (view === "final" && revision.state !== "rejected")).content;
}

const ongoing = (revision: Revision): boolean => (revision.state ?? "open") === "open";

function marksOf(content: DocumentContent, annotations: readonly Annotation[], revisions: readonly Revision[], active: string | undefined, press: boolean, words: DocumentWords): MarkMap {
  const map = new Map<string, LeafMark[]>();
  const add = (leaf: string, mark: LeafMark) => {
    const list = map.get(leaf);
    if (list) list.push(mark);
    else map.set(leaf, [mark]);
  };
  const shown = annotations.filter((annotation) => !annotation.resolved || annotation.id === active);
  const places = placeMarks(content, [...shown, ...revisions]);
  for (const annotation of shown) {
    const first = annotation.comments?.[0];
    places.get(annotation.id)?.spans.forEach((span, at) => add(span.block, {
      id: annotation.id, variant: first ? "comment" : "highlight", start: span.start, end: span.end, tone: annotation.tone ?? "yellow",
      active: annotation.id === active, press, head: at === 0,
      label: first ? `${words.commentBy(first.author.name)}：${first.text}` : words.markHint,
    }));
  }
  for (const revision of revisions) {
    const place = places.get(revision.id);
    if (!place) continue;
    const kind = kindOfRevision(revision);
    const label = `${words.revisionKind[kind]}${revision.insert ? `：${revision.insert}` : ""}`;
    place.spans.forEach((span, at) => add(span.block, {
      id: revision.id, variant: kind === "insert" ? "added" : "removed", start: span.start, end: span.end,
      active: revision.id === active, press, head: at === 0, label,
      ...(revision.insert && at === place.spans.length - 1 ? { ghost: { variant: "added" as const, text: revision.insert } } : {}),
    }));
  }
  return map;
}

/* ---------- 文章 ---------- */

export interface ArticleProps extends Omit<HTMLAttributes<HTMLElement>, "content" | "children">, ArticleLook {
  content: DocumentContent | readonly Block[];
  sources?: readonly Source[] | undefined;
  annotations?: readonly Annotation[] | undefined;
  revisions?: readonly Revision[] | undefined;
  revisionView?: RevisionView | undefined;
  /** 正在看的那条标注或建议。 */
  currentMark?: string | undefined;
  /** 按了一条标注，或按在空处（undefined）。给了它标注才可以按。 */
  onCurrentMarkChange?: ((id: string | undefined) => void) | undefined;
  onMarkHover?: ((id: string | undefined) => void) | undefined;
  /** 换掉某种内容的画法。放在组件外面，别每次新建。 */
  parts?: ArticleParts | undefined;
  /** 外面的图：`show` 照常取，是默认；`ask` 按一下才取，正文是别人或智能体写的就用它。 */
  pictures?: "show" | "ask" | undefined;
  /** 标题前写上 1.2.3。 */
  numbered?: boolean | undefined;
  /** 嵌在别的页面里时，把标题整体降几级。 */
  headingShift?: number | undefined;
  citations?: CitationStyle | undefined;
  /** 文末列出引用过的资料，默认列。 */
  sourceList?: boolean | undefined;
  /** 页面元素 id 的前缀，默认自动生成。 */
  prefix?: string | undefined;
  /** 点了文内链接。返回 false 就由外面来走。 */
  onNavigate?: ((id: string) => boolean | void) | undefined;
  /** 点了网址或文件。要自己打开就 preventDefault。 */
  onOpenLink?: ((href: string, event: MouseEvent<HTMLAnchorElement>) => void) | undefined;
  /** 勾选待办。给了它复选框才可以按。 */
  onTask?: ((itemId: string, checked: boolean) => void) | undefined;
  onImage?: ((figure: FigureBlock) => void) | undefined;
  onHeadingLink?: ((heading: { id: string; text: string }) => void) | undefined;
  /** 正文前后的内容，例如篇首、反馈。 */
  before?: ReactNode;
  after?: ReactNode;
  /** 末尾还在写。 */
  writing?: boolean | undefined;
  ref?: Ref<HTMLElement> | undefined;
}

const none: readonly never[] = [];
const noParts: ArticleParts = {};

function numbersOf(items: readonly OutlineItem[], before = "", into = new Map<string, string>()): Map<string, string> {
  items.forEach((item, at) => {
    const number = `${before}${at + 1}`;
    into.set(item.id, number);
    numbersOf(item.children, `${number}.`, into);
  });
  return into;
}

/** 只有一个一级标题时它是篇名，不编号，从二级起算。 */
export function headingNumbers(content: DocumentContent | readonly Block[]): Map<string, string> {
  const outline = outlineOf(content, 6);
  return numbersOf(outline.length === 1 && outline[0].level === 1 ? outline[0].children : outline);
}

export function Article({
  content: given, sources = none, annotations = none, revisions = none, revisionView = "marks", currentMark, onCurrentMarkChange, onMarkHover,
  parts = noParts, pictures = "show", numbered, headingShift = 0, citations = "number", sourceList = true, prefix: givenPrefix,
  scale, measure, typeface, leading, indent, justify, titles, onNavigate, onOpenLink, onTask, onImage, onHeadingLink, before, after, writing,
  className, style, ref, onClick, onKeyDown, onPointerOver, onPointerLeave, ...rest
}: ArticleProps) {
  const words = useDocumentWords();
  const generated = useId().replace(/[^\w-]/gu, "");
  const prefix = givenPrefix ?? `du-${generated}-`;
  const root = useRef<HTMLElement>(null);
  const setRoot = useMemo(() => mergeRefs<HTMLElement>(root, ref), [ref]);
  const cameFrom = useRef(new Map<string, Element>());

  const content = useMemo(() => contentInView(given, revisions, revisionView), [given, revisions, revisionView]);
  const pressable = onCurrentMarkChange !== undefined;
  const marks = useMemo(
    () => marksOf(content, annotations, revisionView === "marks" ? revisions.filter(ongoing) : none, currentMark, pressable, words),
    [content, annotations, revisions, revisionView, currentMark, pressable, words],
  );

  const references = useMemo(() => referencesOf(content.blocks), [content]);
  const { notes, footnotes } = useMemo(() => {
    const written = new Map((content.footnotes ?? []).map((note) => [note.id, note]));
    const map = new Map<string, { number: number; note?: Footnote }>();
    for (const id of new Set([...references.notes, ...written.keys()])) {
      const note = written.get(id);
      map.set(id, { number: map.size + 1, ...(note ? { note } : {}) });
    }
    return { notes: map, footnotes: [...map.values()].flatMap((entry) => (entry.note ? [entry.note] : [])) };
  }, [content.footnotes, references]);
  const known = useMemo(() => new Map(sources.map((source) => [source.id, source])), [sources]);
  const citeNumbers = useMemo(() => new Map(references.sources.map((id, at) => [id, at + 1])), [references]);
  const cited = references.sources.flatMap((id) => { const source = known.get(id); return source ? [source] : []; });
  const numbers = useMemo(() => (numbered ? headingNumbers(content) : new Map<string, string>()), [numbered, content]);

  const navigate = useLatest((id: string, keyboard: boolean) => {
    if (onNavigate?.(id) === false || !root.current) return;
    const target = root.current.querySelector<HTMLElement>(`#${CSS.escape(prefix + id)}`) ?? leafElement(root.current, id);
    if (target) reveal(target, { align: true, at: 0.1, flash: true, focus: keyboard });
  });
  const toNote = useLatest((id: string, from: Element | null) => {
    if (from) cameFrom.current.set(id, from);
    const target = root.current?.querySelector(`#${CSS.escape(`${prefix}note-${id}`)}`);
    if (target) reveal(target, { at: 0.4, flash: true, focus: true });
  });
  const toReference = useLatest((id: string) => {
    const last = cameFrom.current.get(id);
    const target = last?.isConnected ? last : root.current?.querySelector(`[data-du-note="${CSS.escape(id)}"]`);
    if (target) reveal(target, { at: 0.4, flash: true, focus: true });
  });
  const link = useLatest(onOpenLink);
  const task = useLatest(onTask);
  const image = useLatest(onImage);
  const headingLink = useLatest(onHeadingLink);
  const [canTask, canImage, canLinkHeading] = [Boolean(onTask), Boolean(onImage), Boolean(onHeadingLink)];
  const value = useMemo<ArticleValue>(() => ({
    prefix, parts, asks: pictures === "ask", headingShift, numbers, notes, sources: known, citeNumbers, citations, navigate, toNote, toReference, link,
    task: canTask ? task : undefined, image: canImage ? image : undefined, headingLink: canLinkHeading ? headingLink : undefined,
  }), [prefix, parts, pictures, headingShift, numbers, notes, known, citeNumbers, citations, navigate, toNote, toReference, link, task, image, headingLink, canTask, canImage, canLinkHeading]);

  const markAt = (target: EventTarget): string[] => {
    const node = target instanceof Element ? target.closest("[data-du-mark]") : null;
    return node && root.current?.contains(node) ? (node.getAttribute("data-du-mark") ?? "").split(" ").filter(Boolean) : [];
  };
  const press = (ids: string[]) => {
    // 几条叠在一处时，再按一次轮到下一条
    const at = currentMark ? ids.indexOf(currentMark) : -1;
    onCurrentMarkChange?.(ids[(at + 1) % ids.length]);
  };

  const look = lookProps({ scale, measure, typeface, leading, indent, justify, titles });
  return (
    <article ref={setRoot} {...rest} {...look} style={{ ...look.style, ...style }} className={cx("du-documents-prose", "du-documents-article", className)} data-writing={writing || undefined}
      onClick={(event) => {
        onClick?.(event);
        if (event.defaultPrevented || !onCurrentMarkChange || !(event.target instanceof Element) || !root.current?.contains(event.target)) return;
        if (event.target.closest("a[href], button, input, summary") || window.getSelection()?.isCollapsed === false) return;
        const ids = markAt(event.target);
        if (ids.length > 0) press(ids);
        else if (currentMark !== undefined) onCurrentMarkChange(undefined);
      }}
      onKeyDown={(event: KeyboardEvent<HTMLElement>) => {
        onKeyDown?.(event);
        if (event.defaultPrevented || !onCurrentMarkChange || (event.key !== "Enter" && event.key !== " ")) return;
        if (!(event.target instanceof Element) || !event.target.hasAttribute("data-du-mark")) return;
        event.preventDefault();
        press(markAt(event.target));
      }}
      onPointerOver={(event: PointerEvent<HTMLElement>) => { onPointerOver?.(event); onMarkHover?.(markAt(event.target)[0]); }}
      onPointerLeave={(event: PointerEvent<HTMLElement>) => { onPointerLeave?.(event); onMarkHover?.(undefined); }}>
      <ArticleContext value={value}>
        {before}
        <MarksContext value={marks}>
          <div className="du-documents-body"><Blocks blocks={content.blocks} /></div>
          <Footnotes notes={footnotes} />
        </MarksContext>
        {sourceList && cited.length > 0 && <SourceList sources={cited} numbers={cited.map((source) => citeNumbers.get(source.id) ?? 0)} />}
        {after}
      </ArticleContext>
    </article>
  );
}

/* ---------- Markdown ---------- */

/** Markdown 读成结构。文字变长时，没变的块保持原样，不会重画。 */
export function useMarkdown(text: string, { breaks, streaming, basic }: MarkdownOptions = {}): DocumentContent {
  const shown = useDeferredValue(text);
  const [kept] = useState<{ last?: DocumentContent }>(() => ({}));
  return useMemo(() => {
    const next = reuse(kept.last, parseMarkdown(shown, { breaks, streaming, basic }));
    kept.last = next;
    return next;
  }, [kept, shown, breaks, streaming, basic]);
}

export interface MarkdownProps extends Omit<ArticleProps, "content" | "writing"> {
  text: string;
  /** 单个换行也另起一行。对话消息里常用。 */
  breaks?: boolean | undefined;
  /** 文字还在生长。没写完的加粗、代码、链接和表格先按写完的样子显示。 */
  streaming?: boolean | undefined;
  /**
    只认没打算写成文章的人也会用的写法：公式、高亮、引用资料、HTML、实体和开头的说明项都照原样当文字。
    说出来的话用 `{...spoken}`，Markdown 文件用 `{...filed}`，别自己拼。
  */
  basic?: boolean | undefined;
}

export function Markdown({ text, breaks, streaming, basic, ...rest }: MarkdownProps) {
  const content = useMarkdown(text, { breaks, streaming, basic });
  return <Article {...rest} content={content} writing={streaming} />;
}

/* ---------- 去某处 ---------- */

/** 带读者去一条锚点。root 是文章或任何带 data-du-text 的内容。找不到时返回 false。 */
export function revealAnchor(root: HTMLElement, anchor: TextAnchor, options?: RevealOptions): boolean {
  const place = resolveAnchor(indexElement(root), anchor);
  const range = place && rangeOf(root, place.spans);
  if (!range) return false;
  reveal(range, options);
  return true;
}

/** 带读者去一条标注或建议，按它画出来的样子找，原文换了显示方式也找得到。 */
export function revealMark(root: HTMLElement, id: string, options?: RevealOptions): boolean {
  const mark = root.querySelector(`[data-du-mark~="${CSS.escape(id)}"]`);
  if (!mark) return false;
  reveal(mark, options);
  return true;
}
