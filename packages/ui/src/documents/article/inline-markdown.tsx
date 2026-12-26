import { use, useMemo, type HTMLAttributes } from "react";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { parseInline, type Inline } from "@daoris/documents";
import { ArticleContext, type ArticleParts } from "./context.ts";
import { useInlines } from "./inline.tsx";
import "./article.css";

export interface InlineMarkdownProps extends HTMLAttributes<HTMLSpanElement>, Pick<RootProps<HTMLSpanElement>, "ref"> {
  text: string;
  /** 话里的“@名字”认成提到的人。 */
  people?: readonly { id: string; name: string }[] | undefined;
  /** 换行照样换行，默认是。 */
  breaks?: boolean;
  /** 只认基本写法，$、==、标签这些照原样当文字。批注和评论用它。 */
  basic?: boolean;
  /** 换掉链接、图片或行内代码的画法，和 `Article` 的同名属性一样。放在组件外面，别每次新建。 */
  parts?: ArticleParts | undefined;
}

/** 名字长的先认，“林见”不会抢走“林见青”。 */
function withMentions(inlines: readonly Inline[], people: readonly { id: string; name: string }[]): Inline[] {
  const names = [...people].sort((a, b) => b.name.length - a.name.length);
  const cut = (text: string): Inline[] => {
    for (const { id, name } of names) {
      const at = text.indexOf(`@${name}`);
      if (at >= 0) return [...cut(text.slice(0, at)), { type: "mention", id, label: name }, ...cut(text.slice(at + name.length + 1))];
    }
    return text ? [{ type: "text", text }] : [];
  };
  return inlines.flatMap((inline): Inline[] => inline.type === "text" ? cut(inline.text) : "children" in inline ? [{ ...inline, children: withMentions(inline.children, people) }] : [inline]);
}

const Line = ({ inlines }: { inlines: readonly Inline[] }) => <>{useInlines(undefined, inlines)}</>;

/** 一小段话：认加粗、代码和链接，不认标题和列表。批注、摘要、单元格里用。 */
export function InlineMarkdown({ text, breaks = true, basic = false, people, parts, className, ref, ...rest }: InlineMarkdownProps) {
  const inlines = useMemo(() => { const parsed = parseInline(text, { breaks, basic }); return people?.length ? withMentions(parsed, people) : parsed; }, [text, breaks, basic, people]);
  const around = use(ArticleContext);
  const value = useMemo(() => (parts ? { ...around, parts } : around), [around, parts]);
  return <span ref={ref} {...rest} className={cx("du-documents-prose", "du-documents-inline", className)}><ArticleContext value={value}><Line inlines={inlines} /></ArticleContext></span>;
}
