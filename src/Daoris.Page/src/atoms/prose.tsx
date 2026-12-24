import type { ReactNode } from "react";
import { leafId } from "@daoris/documents";
import { Blocks, Figure, Leaf, type ArticleParts } from "@daoris/ui/documents";
import { ui } from "../core/translate.ts";
import { CodeBlock } from "./code.tsx";
import { Grid } from "./grid.tsx";
import "./prose.css";

/// How a place shows an address someone wrote: what it opens there, or only its words.
export type Lead = (to: string, children: ReactNode) => ReactNode;

// The components lay the words out, and the page's own design begins again in each of these.
const Part = ({ children }: { children: ReactNode }) => <div data-page-slot=""><div className="prose-part">{children}</div></div>;
const Within = ({ children }: { children: ReactNode }) => <span data-page-slot="">{children}</span>;

const carried = (src: string) => /^data:image\//i.test(src);

/// What the page draws itself in written words, whoever wrote them: addresses, code and tables. Everything else is the components' own.
/// Only a picture carried in the words is drawn. One that lives elsewhere is a way to it, so nothing is fetched by reading.
export const partsOf = (lead: Lead): ArticleParts => ({
  // An address in the same words is followed in them.
  link: ({ href, children }) => href.startsWith("#") ? undefined : <Within>{lead(href, Array.isArray(children) && !children.length ? href : children)}</Within>,
  image: ({ src, alt, linked }) => carried(src) ? <Within><img className="preview-image" alt={alt} src={src} /></Within> : linked ? alt || src : <Within>{lead(src, alt || src)}</Within>,
  figure: block => carried(block.src)
    ? <Figure src={block.src} alt={block.alt} caption={block.caption && <Leaf as="figcaption" leaf={leafId.caption(block)} inlines={block.caption} />} />
    : <p><Within>{lead(block.src, block.alt || block.src)}</Within></p>,
  code: block => <Part><CodeBlock language={block.language} label={block.title} text={block.text} /></Part>,
  table: block => {
    const cell = (row: number, column: number) => <Leaf as="span" leaf={leafId.cell(block, row, column)} inlines={(row < 0 ? block.head : block.rows[row]!)[column]!} />;
    return <Part><Grid label={ui("document.table")} sides={block.align} head={block.head.map((_, column) => cell(-1, column))} rows={block.rows.map((row, at) => row.map((_, column) => cell(at, column)))} /></Part>;
  },
  grid: block => <Part><div className="grid" role="region" aria-label={ui("document.table")} tabIndex={0}><table><tbody>
    {block.rows.map((row, at) => <tr key={at}>{row.map(({ children, wide, tall }, column) => {
      const Cell = at < block.head ? "th" : "td";
      return <Cell key={column} colSpan={wide} rowSpan={tall}><Blocks blocks={children} /></Cell>;
    })}</tr>)}
  </tbody></table></div></Part>,
});
