// 文件的名字。放不下时省略的是中间，扩展名和末尾几个字一直看得见。
import { Highlight, VisuallyHidden } from "../../foundation/text.tsx";
import { splitName } from "../shelf/names.ts";
import "../styles/parts.css";

/** 正在找的时候整个名字照样标出来，不分成两截。 */
export function FileName({ children, query = "", end: most }: { children: string; query?: string; /** 末尾留多宽，一个汉字算 2。 */ end?: number }) {
  const [start, end] = query ? [children, ""] : splitName(children, most);
  return end
    ? <span className="du-outputs-name"><VisuallyHidden>{children}</VisuallyHidden><span aria-hidden="true" className="du-outputs-ellipsis">{start}</span><span aria-hidden="true">{end}</span></span>
    : <span className="du-outputs-ellipsis"><Highlight query={query}>{children}</Highlight></span>;
}
