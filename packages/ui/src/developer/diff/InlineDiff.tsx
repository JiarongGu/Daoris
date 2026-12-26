/** 一句话改了哪里：删掉的划线、新增的铺底，写在同一行。标题、配置值、提示词的小改动用它。 */
import { useMemo } from "react";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { diffWords } from "../core/diff.ts";
import { useWords } from "../words.ts";
import "../styles/base.css";
import "../styles/diff.css";

export function InlineDiff({ before, after, className, style, ref }: { before: string; after: string } & RootProps<HTMLSpanElement>) {
  const words = useWords();
  const parts = useMemo(() => {
    if (before === after) return [{ kind: "same", text: after }];
    const spans = diffWords(before, after);
    if (!spans) return [{ kind: "del", text: before }, { kind: "add", text: after }].filter((part) => part.text);
    const result: { kind: string; text: string }[] = [];
    let oldAt = 0;
    let newAt = 0;
    let del = 0;
    let add = 0;
    // 两边没变的部分逐字对应，沿着它往前走，遇到变动先放删的再放增的。
    while (oldAt < before.length || newAt < after.length) {
      if (spans.old[del]?.from === oldAt) {
        const span = spans.old[del++];
        result.push({ kind: "del", text: before.slice(span.from, span.to) });
        oldAt = span.to;
      } else if (spans.new[add]?.from === newAt) {
        const span = spans.new[add++];
        result.push({ kind: "add", text: after.slice(span.from, span.to) });
        newAt = span.to;
      } else {
        const length = Math.max(1, Math.min((spans.old[del]?.from ?? before.length) - oldAt, (spans.new[add]?.from ?? after.length) - newAt));
        result.push({ kind: "same", text: after.slice(newAt, newAt + length) });
        oldAt += length;
        newAt += length;
      }
    }
    return result;
  }, [before, after]);
  return (
    <span style={style} ref={ref} className={cx("du-developer-inline-diff", className)}>
      {parts.map((part, index) => part.kind === "del" ? <del key={index}><span className="du-foundation-hidden">{words.deletedLine}</span>{part.text}</del>
        : part.kind === "add" ? <ins key={index}><span className="du-foundation-hidden">{words.addedLine}</span>{part.text}</ins>
          : <span key={index}>{part.text}</span>)}
    </span>
  );
}
