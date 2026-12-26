// An agent's words as a document. Documents reads and draws them; a conversation decides what may be pressed and what is fetched.
import { createContext, use, useMemo, useState, type ReactNode } from "react";
import { spoken } from "@daoris/documents";
import { Markdown } from "../documents/article/Article.tsx";
import type { ArticleParts } from "../documents/article/context.ts";
import { Icon } from "../foundation/Icon.tsx";
import { MessageCode } from "./CodeBlock";
import { cx, useLatest, useSize } from "./core/hooks";
import { PartContext } from "./core/Seek";
import { useWords } from "./ConversationProvider";
import type { ConversationHandlers, ConversationSize } from "./types";
import "./base.css";
import "./prose.css";

type OnLink = ConversationHandlers["onOpenLink"];
export type InlineFiles = (name: string) => { path: string; open: () => void } | undefined;
export const InlineFilesContext = createContext<InlineFiles | undefined>(undefined);

// An address an agent wrote can carry words of the conversation to whoever owns it, so nothing is fetched before the person asks.
function Picture({ src, alt }: { src: string; alt: string }) {
  const words = useWords(), [state, setState] = useState<"asked" | "shown" | "failed">("asked");
  if (state === "shown") return <img className="du-conversation-prose-shown" src={src} alt={alt} referrerPolicy="no-referrer" onError={() => setState("failed")} />;
  return <button type="button" className="du-conversation-prose-picture" title={src} onClick={() => setState("shown")}><Icon name="image" size="md" />{state === "failed" ? words.pictureFailed : words.picture(alt)}</button>;
}

const web = /^(?:https?|mailto):/i, scheme = /^[a-z][a-z\d+.-]+:/i, file = /^file:|^[^:]*\.[^:]*:\d+(?::\d+)?$/i;

/** The web opens, a file is handed to the host, and any other scheme could run something, so it stays words. */
function link(href: string, children: ReactNode, follow?: () => void): ReactNode {
  if (web.test(href)) return <a href={href} target="_blank" rel="noreferrer noopener" title={href} onClick={event => { if (follow) { event.preventDefault(); follow(); } }}>{children}</a>;
  if (!href || scheme.test(href) && !file.test(href)) return <>{children}</>;
  return follow ? <button type="button" className="du-conversation-prose-file" title={href} onClick={follow}>{children}</button> : <span title={href}>{children}</span>;
}

export interface MessageProseProps {
  /** Markdown 文字。里面的 HTML 原样显示，不会执行。 */
  text: string;
  /** 还在写，末尾显示光标。 */
  live?: boolean;
  onOpenLink?: OnLink;
  size?: ConversationSize;
  /** 这段文字是一条内容里的哪一部分，查找和跳转靠它找过来。 */
  part?: string;
  className?: string;
}

export function MessageProse({ text, live, onOpenLink, size, part, className }: MessageProseProps) {
  const scale = useSize(size), around = use(PartContext), latest = useLatest(onOpenLink), given = !!onOpenLink;
  const files = use(InlineFilesContext);
  const parts = useMemo<ArticleParts>(() => {
    const draw = (href: string, children: ReactNode) => link(href, children, given ? () => latest.current?.(href) : undefined);
    const picture = (src: string, alt: string, linked = false) => linked ? alt || src : /^https?:/i.test(src) ? <Picture key={src} src={src} alt={alt} /> : draw(src, alt || src);
    return {
      code: block => <MessageCode code={block.text} language={block.language} title={block.title} live={block.unfinished} size={scale} />,
      inlineCode: (text, children) => {
        const file = files?.(text);
        return file && <button type="button" className="du-conversation-prose-file" title={file.path} onClick={file.open}>{children}</button>;
      },
      link: ({ href, children }) => href.startsWith("#") ? undefined : draw(href, Array.isArray(children) && !children.length ? href : children),
      image: ({ src, alt, linked }) => picture(src, alt, linked),
      figure: ({ src, alt }) => <p>{picture(src, alt)}</p>,
    };
  }, [given, latest, scale, files]);
  // The page's own headings stand above these, so a first heading here is a third one there.
  return <PartContext value={part ?? around}><Markdown role="presentation" {...{ "data-part": part }} className={cx("du-conversation-prose", className)} text={text} {...spoken} streaming={live} headingShift={2} measure="full" parts={parts} /></PartContext>;
}
