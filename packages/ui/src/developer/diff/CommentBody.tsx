/** 评论正文：按 Markdown 的基本写法读，代码块，以及能直接采用的建议。 */
import { memo, useMemo } from "react";
import { spoken } from "@daoris/documents";
import { Markdown } from "../../documents/article/Article.tsx";
import type { ArticleParts } from "../../documents/article/context.ts";
import { Button } from "../../foundation/Button.tsx";
import { diffWords, pairLines, type DiffLine } from "../core/diff.ts";
import { highlightLines } from "../core/highlight.ts";
import { bodyParts } from "../core/review.ts";
import { CodeBlock } from "../code/CodeBlock.tsx";
import { Icon } from "../parts/icons.tsx";
import { LineText, type Mark } from "../parts/LineText.tsx";
import { useWords } from "../words.ts";
import "../styles/base.css";
import "../styles/review.css";

const web = /^(?:https?|mailto):/i;
const picture = ({ src, alt }: { src: string; alt: string }) => web.test(src)
  ? <a href={src} target="_blank" rel="noreferrer">{alt || src}</a> : <span title={src}>{alt || src}</span>;

/** 只有网址能按；图不自己载入，写的人不会因此知道谁看过。 */
const PARTS: ArticleParts = {
  link: ({ href, children }) => web.test(href) ? undefined : <span title={href}>{children}</span>,
  image: picture,
  figure: (block) => <p>{picture(block)}</p>,
};

export interface CommentBodyProps {
  body: string;
  language?: string;
  /** 评论所在的原来几行，建议据此画成对照。 */
  original?: readonly string[];
  onApply?: (lines: readonly string[]) => void;
  applying?: boolean;
}

export const CommentBody = memo(function CommentBody({ body, language = "text", original, onApply, applying }: CommentBodyProps) {
  const parts = useMemo(() => bodyParts(body), [body]);
  return (
    <div className="du-developer-prose">
      {parts.map((part, index) => part.kind === "text"
        // 评论里的换行照样换，写的人是按聊天的习惯敲的。
        ? <Markdown key={index} role="presentation" text={part.text} {...spoken} measure="full" headingShift={3} parts={PARTS} />
        : part.kind === "code" ? <CodeBlock key={index} value={part.text} language={part.language || language} size="sm" />
          : <Suggestion key={index} lines={part.lines} original={original} language={language} onApply={onApply} applying={applying} />)}
    </div>
  );
});

function Suggestion({ lines, original = [], language, onApply, applying }: {
  lines: readonly string[]; original?: readonly string[]; language: string; onApply?: (lines: readonly string[]) => void; applying?: boolean;
}) {
  const words = useWords();
  const rows = useMemo(() => {
    const before = highlightLines(original, language);
    const after = highlightLines(lines, language);
    const dels: DiffLine[] = original.map((text, index) => ({ kind: "del", text, oldLine: index }));
    const adds: DiffLine[] = lines.map((text, index) => ({ kind: "add", text, newLine: index }));
    const marks = new Map<DiffLine, Mark[]>();
    for (const pair of pairLines(dels, adds)) {
      const changed = pair.alike && pair.del && pair.add ? diffWords(pair.del.text, pair.add.text) : null;
      if (!changed) continue;
      marks.set(pair.del!, changed.old.map((span) => ({ ...span, kind: "removed" as const })));
      marks.set(pair.add!, changed.new.map((span) => ({ ...span, kind: "added" as const })));
    }
    return [
      ...dels.map((line, index) => ({ line, tokens: before[index], marks: marks.get(line) })),
      ...adds.map((line, index) => ({ line, tokens: after[index], marks: marks.get(line) })),
    ];
  }, [lines, original, language]);
  return (
    <div className="du-developer-suggestion">
      <header>
        <Icon name="suggest" size="sm" /><span>{words.suggestion}</span>
        {onApply && <Button size="xs" busy={applying} onClick={() => onApply(lines)}>{words.applySuggestion}</Button>}
      </header>
      <div className="du-developer-suggestion-code" tabIndex={0} role="group" aria-label={words.suggestion}>
        {rows.map(({ line, tokens, marks }, index) => (
          <div key={index} data-kind={line.kind}>
            <span aria-hidden="true">{line.kind === "del" ? "−" : "+"}</span><LineText text={line.text} tokens={tokens} marks={marks} />
          </div>
        ))}
        {!lines.length && <p>{words.suggestDelete}</p>}
      </div>
    </div>
  );
}
