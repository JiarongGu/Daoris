// 长的先列几行，其余按一下在原处展开。对话里的文件、面板里的交付和过程都用它。
import { useState, type ReactNode } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { useWords } from "../words.ts";
import "../styles/parts.css";
import "../styles/reply.css";

export interface FewProps<T> {
  all: readonly T[];
  /** 先列几行。 */
  most: number;
  /** 一次再展开几行。很长的分几次，不一下子全画出来。 */
  by?: number;
  /** 先列最后的几行。按先后排的过程，最近的在后面。 */
  last?: boolean;
  /** 这几行再长也不收：正在进行的、没成的、正开着的。 */
  keep?: (one: T) => boolean;
  /** 展开到几行由外面记着，离开再回来还是这么多。不给就自己记。 */
  extent?: { shown: number | undefined; onShown: (shown: number) => void } | undefined;
  /** 有收着的时候，展开那一行的右边另给一条路，例如去旁边看全部。 */
  beside?: ReactNode;
  /** 收着的是跟着上一件来的，展开那一行也缩进一级。 */
  under?: boolean | undefined;
  children: (one: T) => ReactNode;
}

/** 放在列表里，每一行自己是 li。只多出一行时直接列出来，不拿一个按钮换它。 */
export function Few<T>({ all, most, by = 50, last, keep, extent, beside, under, children }: FewProps<T>) {
  const words = useWords();
  const [own, setOwn] = useState(0), grow = extent?.onShown ?? setOwn;
  const count = Math.max(most, extent ? extent.shown ?? 0 : own);
  const shown = all.length <= count + 1 ? all : all.filter((one, at) => (last ? at >= all.length - count : at < count) || keep?.(one));
  const rest = all.length - shown.length, some = rest > by + 1;
  return <>
    {shown.map(children)}
    {(rest > 0 || count > most && all.length > most + 1) && (
      <li className={beside ? "du-outputs-rest" : undefined} data-under={under || undefined}><button type="button" className="du-outputs-more" data-outputs-stop aria-expanded={rest === 0} onClick={({ currentTarget }) => {
        grow(rest === 0 ? 0 : some ? count + by : Infinity);
        // 收起以后上面忽然短了，按过的这一行要还在眼前。
        if (rest === 0) requestAnimationFrame(() => currentTarget.scrollIntoView({ block: "nearest" }));
      }}>
        <Icon name="chevronDown" size="sm" />{rest === 0 ? words.fewer : some ? words.someRows(by, rest) : words.moreRows(rest)}
      </button>{beside}</li>
    )}
  </>;
}
