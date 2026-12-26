// 名字以外的几句：从哪里来或在哪个文件夹、写过几次、它自己开头说了什么。宽的时候接在名字后面，窄的时候在名字下面占满一行，不和名字、时间抢地方。
import { useMemo } from "react";
import { Highlight } from "../../foundation/Text.tsx";
import { splitName, spoken } from "../shelf/names.ts";
import { useWords } from "../words.ts";
import { FileName } from "./FileName.tsx";
import "../styles/parts.css";

export interface RowToldProps {
  /** 同名的几件靠这一截分清，放在最外层的给空字符串。最后才让位，要截也留住末尾。 */
  apart?: string | undefined;
  /** 位置、次数这些短话。 */
  told?: string | undefined;
  trouble?: boolean | undefined;
  /** 它自己说的话，全文。露出开头一行；正在找的时候露出对上的那一行。 */
  says?: string | undefined;
  /** 和别的几件开头一样时，从不同的地方露起的那一截。由 `openApart` 给出。 */
  opens?: string | undefined;
  query?: string | undefined;
  /** 不看这几句就认不出是哪一件，窄的时候值得另占一行。 */
  below?: boolean | undefined;
}

export function RowTold({ apart, told, trouble, says, opens, query = "", below }: RowToldProps) {
  const words = useWords(), line = useMemo(() => query === "" && opens || says && spoken(says, query), [says, opens, query]);
  if (apart === undefined && !told && !line) return null;
  return (
    <span className="du-outputs-row-told" data-below={below || undefined}>
      {apart !== undefined && (splitName(apart, 24)[1] ? <small data-apart><FileName end={24}>{apart}</FileName></small> : <small className="du-outputs-ellipsis" data-apart>{apart || words.outermost}</small>)}
      {told && <small className="du-outputs-ellipsis" data-trouble={trouble || undefined}>{told}</small>}
      {line && <small className="du-outputs-ellipsis" data-says><Highlight query={query}>{line}</Highlight></small>}
    </span>
  );
}
