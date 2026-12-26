import { isOutside, OutsidePicture } from "./OutsidePicture.tsx";
import type { RootProps } from "../../foundation/utils.ts";
import { Fragment, use, type HTMLAttributes, type ReactNode } from "react";
import { mentionText, plainText, type Inline } from "@daoris/documents";
import { ArticleContext, MarksContext, type ArticleValue, type LeafMark } from "./context.ts";
import { CitationMark, NoteReference } from "./Notes.tsx";
import { useDocumentWords } from "../words.tsx";
import "./article.css";

interface Cursor {
  at: number;
  /** 前面紧挨着的不是文字，落在这里的插入由下一段来画。 */
  fresh: boolean;
  marks: readonly LeafMark[];
  drawn: Set<LeafMark>;
  named: Set<string>;
  hint: string;
  /** 正在链接里面。 */
  linked: boolean;
}

const rank: Record<LeafMark["variant"], number> = { removed: 3, added: 2, comment: 1, highlight: 0 };

function ghosts(position: number, cursor: Cursor): ReactNode[] {
  return cursor.marks.filter((mark) => mark.ghost && mark.end === position && !cursor.drawn.has(mark)).map((mark) => {
    cursor.drawn.add(mark);
    const { variant, text } = mark.ghost as NonNullable<LeafMark["ghost"]>;
    const Tag = variant === "added" ? "ins" : "del";
    const alone = mark.start === mark.end;
    return (
      <Tag key={`ghost-${mark.id}-${position}`} className="du-documents-mark" data-du-skip="" data-variant={variant} data-ghost="" data-active={mark.active || undefined}
        data-du-mark={mark.press ? mark.id : undefined}
        {...(mark.press && alone && mark.head ? { tabIndex: 0, "aria-description": mark.label ?? cursor.hint } : {})}>
        {text}
      </Tag>
    );
  });
}

/** 按标记的边界把一段文字切开，同一处有几条标记时合成一个元素。 */
function cut(text: string, cursor: Cursor, key: string): ReactNode {
  const from = cursor.at;
  const to = from + text.length;
  const first = cursor.fresh;
  cursor.at = to;
  cursor.fresh = false;
  const near = cursor.marks.filter((mark) => mark.start <= to && mark.end >= from);
  if (near.length === 0) return text;

  const edges = [...new Set([from, to, ...near.flatMap((mark) => [mark.start, mark.end])])].filter((edge) => edge >= from && edge <= to).sort((a, b) => a - b);
  const parts: ReactNode[] = first ? ghosts(from, cursor) : [];
  for (let at = 0; at < edges.length - 1; at += 1) {
    const start = edges[at];
    const end = edges[at + 1];
    const piece = text.slice(start - from, end - from);
    const over = near.filter((mark) => mark.end > mark.start && mark.start <= start && mark.end >= end).sort((a, b) => (a.end - a.start) - (b.end - b.start));
    if (over.length === 0) parts.push(<Fragment key={`${key}:${start}`}>{piece}</Fragment>);
    else {
      const top = over.reduce((best, mark) => (rank[mark.variant] > rank[best.variant] ? mark : best));
      const Tag = top.variant === "added" ? "ins" : top.variant === "removed" ? "del" : "mark";
      const pressed = over.filter((mark) => mark.press);
      const opening = pressed.find((mark) => mark.head && !cursor.named.has(mark.id));
      pressed.forEach((mark) => cursor.named.add(mark.id));
      parts.push(
        <Tag key={`${key}:${start}`} className="du-documents-mark" data-variant={top.variant} data-tone={top.tone} data-active={over.some((mark) => mark.active) || undefined}
          data-du-mark={pressed.length > 0 ? pressed.map((mark) => mark.id).join(" ") : undefined}
          {...(opening ? { tabIndex: 0, "aria-description": opening.label ?? cursor.hint } : {})}>
          {piece}
        </Tag>,
      );
    }
    parts.push(...ghosts(end, cursor));
  }
  return parts;
}

const han = /\p{Script=Han}/u;

function draw(inlines: readonly Inline[], cursor: Cursor, value: ArticleValue, path: string): ReactNode[] {
  return inlines.map((inline, at) => {
    const key = `${path}${at}`;
    const inside = (children: readonly Inline[]) => draw(children, cursor, value, `${key}.`);
    switch (inline.type) {
      case "text": return <Fragment key={key}>{cut(inline.text, cursor, key)}</Fragment>;
      case "code": {
        const children = cut(inline.text, cursor, key);
        return <code key={key}>{cursor.linked ? children : value.parts.inlineCode?.(inline.text, children) ?? children}</code>;
      }
      case "key": return <kbd key={key}>{cut(inline.text, cursor, key)}</kbd>;
      case "math": {
        const drawn = value.parts.math?.(inline.text, false);
        if (drawn === undefined) return <span key={key} className="du-documents-math">{cut(inline.text, cursor, key)}</span>;
        // 画好的公式字数和原文不同，整块跳过，位置仍按原文算
        const start = cursor.at;
        cursor.at += inline.text.length;
        cursor.fresh = true;
        return <span key={key} className="du-documents-math" data-du-length={cursor.at - start} data-du-value={inline.text}>{drawn}</span>;
      }
      case "break": cursor.at += 1; cursor.fresh = true; return <br key={key} />;
      case "mention": {
        const text = mentionText(inline.label);
        const drawn = value.parts.mention?.(inline);
        if (drawn === undefined) return <span key={key} className="du-documents-mention">{cut(text, cursor, key)}</span>;
        cursor.at += text.length;
        cursor.fresh = true;
        return <span key={key} data-du-length={text.length} data-du-value={text}>{drawn}</span>;
      }
      case "image": {
        const drawn = value.parts.image?.({ ...inline, linked: cursor.linked });
        // 图不占正文的位置，里面的字也就不能算进去
        if (drawn !== undefined) return <span key={key} data-du-skip="">{drawn}</span>;
        const outside = value.asks && isOutside(inline.src);
        // 已经在链接里的，按下去是走链接，只留它的说明。
        if (outside && cursor.linked) return <span key={key} data-du-skip="">{inline.alt || inline.src}</span>;
        const picture = <img key={key} className="du-documents-inline-image" data-asked={outside ? "" : undefined} src={inline.src} alt={inline.alt} title={inline.title} loading="lazy" referrerPolicy="no-referrer" />;
        return outside ? <span key={key} data-du-skip=""><OutsidePicture src={inline.src} alt={inline.alt}>{picture}</OutsidePicture></span> : picture;
      }
      case "footnote": return <NoteReference key={key} id={inline.id} />;
      case "citation": return <CitationMark key={key} ids={inline.ids} />;
      case "link": {
        cursor.linked = true;
        const children = inside(inline.children);
        cursor.linked = false;
        const drawn = value.parts.link?.({ href: inline.href, title: inline.title, children });
        return drawn !== undefined ? <Fragment key={key}>{drawn}</Fragment> : <ArticleLink key={key} href={inline.href} title={inline.title}>{children}</ArticleLink>;
      }
      case "strong": return <strong key={key}>{inside(inline.children)}</strong>;
      case "emphasis": {
        // 汉字没有斜体：短的加着重号，长的换楷体
        const text = plainText(inline.children);
        return <em key={key} data-han={han.test(text) ? (text.length <= 16 ? "dots" : "kai") : undefined}>{inside(inline.children)}</em>;
      }
      case "strike": return <s key={key}>{inside(inline.children)}</s>;
      case "mark": return <mark key={key} className="du-documents-inline-mark">{inside(inline.children)}</mark>;
      case "underline": return <u key={key}>{inside(inline.children)}</u>;
      case "superscript": return <sup key={key}>{inside(inline.children)}</sup>;
      case "subscript": return <sub key={key}>{inside(inline.children)}</sub>;
      case "added": return <ins key={key} className="du-documents-inline-added">{inside(inline.children)}</ins>;
      case "removed": return <del key={key} className="du-documents-inline-removed">{inside(inline.children)}</del>;
      // 该先用 worded 换成界面语言；没换的照英文写出来，不丢字
      case "label": return <Fragment key={key}>{cut(plainText([inline]), cursor, key)}</Fragment>;
    }
  });
}

const noMarks: readonly LeafMark[] = [];

/** 一片叶子里的行内内容，连同画在上面的标记。 */
export function useInlines(id: string | undefined, inlines: readonly Inline[]): ReactNode {
  const value = use(ArticleContext);
  const all = use(MarksContext);
  const words = useDocumentWords();
  const cursor: Cursor = { at: 0, fresh: true, marks: (id && all.get(id)) || noMarks, drawn: new Set(), named: new Set(), hint: words.markHint, linked: false };
  const nodes = draw(inlines, cursor, value, "");
  const left = cursor.marks.filter((mark) => mark.ghost && !cursor.drawn.has(mark));
  return left.length > 0 ? [nodes, ...left.map((mark) => <Fragment key={`left-${mark.id}`}>{ghosts(mark.end, cursor)}</Fragment>)] : nodes;
}

/** 代码与公式这类没有行内样式的叶子。 */
export function useMarkedText(id: string, text: string): ReactNode {
  return useInlines(id, [{ type: "text", text }]);
}

export function useHasMarks(id: string): boolean {
  return use(MarksContext).has(id);
}

/** 一片叶子。自己画表格一类的内容时，用它放每一格的字，标注、查找和链接都照常。 */
export interface LeafProps extends HTMLAttributes<HTMLElement>, Pick<RootProps<HTMLTableDataCellElement>, "ref"> {
  as: "p" | "h1" | "h2" | "h3" | "h4" | "h5" | "h6" | "span" | "div" | "td" | "th" | "figcaption" | "caption" | "footer";
  leaf: string;
  inlines: readonly Inline[];
  before?: ReactNode;
  after?: ReactNode;
}

export function Leaf({ as: Tag, leaf, inlines, before, after, ref, ...rest }: LeafProps) {
  const nodes = useInlines(leaf, inlines);
  return <Tag ref={ref} {...rest} data-du-text={leaf}>{before}{nodes}{after}</Tag>;
}

const refused = new Set(["javascript", "vbscript", "data"]);

export interface ArticleLinkProps {
  href: string;
  title?: string | undefined;
  children: ReactNode;
}

/** 正文里的链接。# 开头的在本文里走，网址在外面打开，其余交给应用。 */
export function ArticleLink({ href, title, children }: ArticleLinkProps) {
  const { navigate, link } = use(ArticleContext);
  const scheme = /^([a-z][a-z\d+.-]+):/iu.exec(href)?.[1].toLowerCase();
  if (!href || (scheme && refused.has(scheme))) return <span>{children}</span>;
  const here = href.startsWith("#");
  const outside = scheme === "http" || scheme === "https";
  return (
    <a href={href} title={title} {...(outside ? { target: "_blank", rel: "noreferrer" } : {})}
      onClick={(event) => {
        if (!here) { link?.(href, event); return; }
        event.preventDefault();
        navigate(decode(href.slice(1)), event.detail === 0);
      }}>
      {children}
    </a>
  );
}

function decode(text: string): string {
  try { return decodeURIComponent(text); } catch { return text; }
}
