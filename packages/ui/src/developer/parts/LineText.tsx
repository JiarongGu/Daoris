/** 画一行文字：语法、行内改动、搜索结果几层标记叠在一起，只切一次。 */
import { memo, useState, type ReactNode } from "react";
import type { Token } from "../core/highlight.ts";
import { useWords } from "../words.ts";
import "../styles/base.css";

export interface Mark {
  readonly from: number;
  readonly to: number;
  /** 直接写成 `data-mark`，由样式决定长相。 */
  readonly kind: "found" | "current" | "added" | "removed" | "error" | "warning" | "info" | "focus";
}

/** 默认最多画多少字符，免得一行压缩代码拖垮整页。 */
export const LINE_CAP = 3000;

function paint(text: string, tokens: readonly Token[], marks: readonly Mark[], until: number): ReactNode {
  if (!tokens.length && !marks.length) return text.slice(0, until);
  if (!marks.length) {
    const parts: ReactNode[] = [];
    let at = 0;
    for (const token of tokens) {
      if (token.from >= until) break;
      if (token.from > at) parts.push(text.slice(at, token.from));
      parts.push(<span key={token.from} data-token={token.kind}>{text.slice(token.from, Math.min(token.to, until))}</span>);
      at = token.to;
    }
    if (at < until) parts.push(text.slice(at, until));
    return parts;
  }
  const cuts = new Set<number>([0, until]);
  for (const token of tokens) { cuts.add(token.from); cuts.add(token.to); }
  for (const mark of marks) { cuts.add(mark.from); cuts.add(mark.to); }
  const edges = [...cuts].filter((cut) => cut >= 0 && cut <= until).sort((a, b) => a - b);
  const parts: ReactNode[] = [];
  let token = 0;
  for (let index = 0; index + 1 < edges.length; index++) {
    const from = edges[index];
    const to = edges[index + 1];
    while (token < tokens.length && tokens[token].to <= from) token++;
    const kind = tokens[token] && tokens[token].from <= from ? tokens[token].kind : undefined;
    let names = "";
    for (const mark of marks) if (mark.from <= from && mark.to >= to) names += names ? ` ${mark.kind}` : mark.kind;
    const piece = text.slice(from, to);
    if (names) parts.push(<span key={from} data-token={kind} data-mark={names}>{piece}</span>);
    else if (kind) parts.push(<span key={from} data-token={kind}>{piece}</span>);
    else parts.push(piece);
  }
  return parts;
}

const NONE: readonly never[] = [];

export const LineText = memo(function LineText({ text, tokens = NONE, marks = NONE }: {
  text: string; tokens?: readonly Token[]; marks?: readonly Mark[];
}) {
  const words = useWords();
  const [whole, setWhole] = useState(false);
  // 空行放一个换行，复制出来行数才对。
  if (text === "") return <span className="du-developer-text"><br /></span>;
  const cut = !whole && text.length > LINE_CAP;
  return (
    <span className="du-developer-text">
      {paint(text, tokens, marks, cut ? LINE_CAP : text.length)}
      {cut && (
        <button type="button" className="du-developer-cut" tabIndex={-1} onClick={() => setWhole(true)}>
          {words.moreCharacters(text.length - LINE_CAP)}
        </button>
      )}
    </span>
  );
});
