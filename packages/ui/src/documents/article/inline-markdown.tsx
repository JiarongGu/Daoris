import { use, useMemo, type HTMLAttributes } from "react";
import { cx } from "../../foundation/utils.ts";
import { parseInline, type Inline } from "@daoris/documents";
import { ArticleContext, type ArticleParts } from "./context.ts";
import { useInlines } from "./inline.tsx";
import "./article.css";

export interface InlineMarkdownProps extends HTMLAttributes<HTMLSpanElement> {
  text: string;
  /** 换行照样换行，默认是。 */
  breaks?: boolean;
  /** 只认基本写法，$、==、标签这些照原样当文字。批注和评论用它。 */
  basic?: boolean;
  /** 换掉链接、图片或行内代码的画法，和 `Article` 的同名属性一样。放在组件外面，别每次新建。 */
  parts?: ArticleParts | undefined;
}

const Line = ({ inlines }: { inlines: readonly Inline[] }) => <>{useInlines(undefined, inlines)}</>;

/** 一小段话：认加粗、代码和链接，不认标题和列表。批注、摘要、单元格里用。 */
export function InlineMarkdown({ text, breaks = true, basic = false, parts, className, ...rest }: InlineMarkdownProps) {
  const inlines = useMemo(() => parseInline(text, { breaks, basic }), [text, breaks, basic]);
  const around = use(ArticleContext);
  const value = useMemo(() => (parts ? { ...around, parts } : around), [around, parts]);
  return <span {...rest} className={cx("du-documents-prose", "du-documents-inline", className)}><ArticleContext value={value}><Line inlines={inlines} /></ArticleContext></span>;
}
