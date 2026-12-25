// 打开之前先看一眼。画的都是它自己的开头；没有内容可画的不给卡片，也不拿图标冒充。
import { useEffect, useRef, useState, type RefObject } from "react";
import { DisplayBoundary } from "../../displays/index.ts";
import { filed, Markdown, spoken, type ArticleParts } from "../../documents/index.ts";
import { useLatestRef } from "../../foundation/hooks.ts";
import { useWords } from "../words.ts";
import "../styles/parts.css";
import "../styles/shelf.css";

export type ShelfPeek =
  | { type: "image"; src: string }
  | { type: "markdown"; text: string; /** 换行就是换行，话是一句句说的。 */ breaks?: boolean }
  /** 第一行是表头。 */
  | { type: "table"; rows: readonly (readonly string[])[] }
  /** 一张完整的网页。脚本不运行；要不要拦外面的资源由使用者写进去。 */
  | { type: "page"; html: string }
  | { type: "text"; text: string };

/**
 * 手上有内容就直接给；要读才有的给 `load`，露出来时才读，一张只读一次。
 * `key` 换了会重读，旧的留到新的到。没有可看的给 undefined，或者抛出错误，它就退回一行。
 */
export type ShelfPeekSource = ShelfPeek | { key: string; load: () => Promise<ShelfPeek | undefined> };

/** 一张卡片装得下的开头，截在一行的末尾。 */
export const opening = (text: string) => text.length <= 1200 ? text : text.slice(0, 1200).replace(/\n[^\n]*$/u, "");

/** 最前面几件有得看的做成卡片，其余一样一行。阅读时前后翻，也照 `[...cards, ...rows]` 这个次序。 */
export function leadingPeeks<T extends { peek?: unknown }>(items: readonly T[], most = 4): { cards: readonly T[]; rows: readonly T[] } {
  const cards = items.filter(({ peek }) => peek).slice(0, most);
  return { cards, rows: cards.length ? items.filter((one) => !cards.includes(one)) : items };
}

/** 没有 `peek` 又没有 `waiting`，就是没有可看的。`still` 时不去读新的，已经在读的照样收下。 */
export function usePeek(source: ShelfPeekSource | undefined, spot: RefObject<HTMLElement | null>, still: boolean) {
  const lazy = source && "load" in source ? source : undefined, key = lazy?.key;
  const load = useLatestRef(lazy?.load), asked = useRef<string>(undefined);
  const [seen, see] = useState<{ key: string; peek: ShelfPeek | undefined }>(), [broken, setBroken] = useState<string>();
  useEffect(() => {
    if (key === undefined || still || asked.current === key || !spot.current) return;
    const read = async () => {
      asked.current = key;
      let peek: ShelfPeek | undefined;
      try { peek = await load.current?.(); } catch { /* 读不到就是一行，打开它时自会说明原因。 */ }
      if (asked.current === key) see({ key, peek });
    };
    const watch = new IntersectionObserver((entries) => { if (entries.some((one) => one.isIntersecting)) { watch.disconnect(); void read(); } });
    watch.observe(spot.current);
    return () => watch.disconnect();
  }, [key, still, load, spot]);
  const peek = source && "load" in source ? seen?.peek : source;
  return {
    peek: peek?.type === "image" && peek.src === broken ? undefined : peek, waiting: !!lazy && !seen,
    onBroken: () => { if (peek?.type === "image") setBroken(peek.src); },
  };
}

// 看一眼不去取外面的东西：随文带着的图照画，别处的只留它的说明。
const picture = ({ src, alt }: { src: string; alt?: string | undefined }) => /^data:image\//i.test(src) ? <img src={src} alt="" /> : <span>{alt}</span>;
const own: ArticleParts = { image: picture, figure: picture };

function Drawn({ peek, onBroken }: { peek: ShelfPeek; onBroken: () => void }) {
  switch (peek.type) {
    case "image": return <img src={peek.src} alt="" decoding="async" draggable={false} onError={onBroken} />;
    case "markdown": return <div className="du-outputs-peek-paper"><Markdown text={opening(peek.text)} {...(peek.breaks ? spoken : filed)} headingShift={2} parts={own} /></div>;
    case "table": return <table><tbody>{peek.rows.map((row, at) => <tr key={at}>{row.map((cell, column) => at ? <td key={column}>{cell}</td> : <th key={column}>{cell}</th>)}</tr>)}</tbody></table>;
    case "page": return <iframe title="" tabIndex={-1} scrolling="no" sandbox="" srcDoc={peek.html} />;
    case "text": return <pre className="du-outputs-peek-paper">{opening(peek.text)}</pre>;
  }
}

/** 只给眼睛看：里面的链接和表格都按不到，按下去是打开这一件。 */
export function PeekView({ peek, onBroken }: { peek: ShelfPeek | undefined; onBroken: () => void }) {
  const words = useWords();
  return (
    <div className="du-outputs-peek" data-type={peek?.type ?? "waiting"} aria-hidden="true" inert>
      {peek && <DisplayBoundary inline title={words.broken} resetOn={[peek]}><Drawn peek={peek} onBroken={onBroken} /></DisplayBoundary>}
    </div>
  );
}
