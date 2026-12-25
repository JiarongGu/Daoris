/** 画面上的一行终端文字：颜色、查找标记、选区与能点的链接叠在一起，只切一次。 */
import { memo, type CSSProperties, type ReactNode } from "react";
import { cx } from "../../foundation/utils.ts";
import { ansiColor, type AnsiColor, type AnsiStyle } from "../core/ansi.ts";
import { findLinks, severityOf, type FilePlace, type TextLink } from "../core/paths.ts";
import { cells, clock } from "../core/text.ts";
import type { TerminalMark } from "../core/terminal-reading.ts";
import type { TerminalLine } from "../core/terminal.ts";
import { useWords } from "../words.ts";
import "../styles/base.css";
import "../styles/terminal.css";

// 程序挑颜色时多半想着黑底，往墨色靠一点，浅色下也看得清。
const paint = (color: AnsiColor) => typeof color === "number" && color < 16 ? ansiColor(color) : `color-mix(in oklab, ${ansiColor(color)} 72%, var(--du-ink))`;

const looks = new WeakMap<AnsiStyle, CSSProperties>();
function lookOf(style: AnsiStyle): CSSProperties {
  const known = looks.get(style);
  if (known) return known;
  const { fg, bg, bold, dim, italic, underline, strike, inverse, hidden } = style;
  const behind = inverse ? fg : bg;
  const flipped = inverse && fg === undefined;
  const css: CSSProperties = {
    // 有底色时文字仍用墨色，底色只铺淡淡一层：认得出是哪种颜色，两种主题下都读得清。
    color: flipped ? "var(--_bg)" : behind !== undefined ? "var(--du-ink)" : fg === undefined ? undefined : paint(fg),
    backgroundColor: flipped ? "var(--du-ink)" : behind === undefined ? undefined : `color-mix(in oklab, ${paint(behind)} 28%, transparent)`,
    fontWeight: bold ? 650 : undefined,
    fontStyle: italic ? "italic" : undefined,
    opacity: hidden ? 0 : dim ? 0.72 : undefined,
    textDecorationLine: [underline && "underline", strike && "line-through"].filter(Boolean).join(" ") || undefined,
  };
  looks.set(style, css);
  return css;
}

const links = new WeakMap<TerminalLine, { edition: number; found: readonly TextLink[] }>();
function linksOf(line: TerminalLine): readonly TextLink[] {
  const known = links.get(line);
  if (known?.edition === line.edition) return known.found;
  const own: TextLink[] = [];
  let from = 0;
  for (const { end: to, style } of line.runs ?? []) {
    const url = style?.link;
    if (url?.startsWith("file:")) {
      let path = url.replace(/^file:\/\/[^/]*/, "").replace(/^\/(?=[A-Za-z]:)/, "");
      try { path = decodeURIComponent(path); } catch { /* 不是合法的转义就照原样 */ }
      own.push({ kind: "file", from, to, place: { path } });
    } else if (url) {
      const last = own[own.length - 1];
      if (last?.kind === "url" && last.url === url && last.to === from) last.to = to;
      else own.push({ kind: "url", from, to, url });
    }
    from = to;
  }
  const found = [...own, ...findLinks(line.text).filter((link) => !own.some((mine) => link.from < mine.to && link.to > mine.from))].sort((a, b) => a.from - b.from);
  links.set(line, { edition: line.edition, found });
  return found;
}

const BEYOND = /[^\x00-\u02ff]/;

interface Drawing {
  line: TerminalLine;
  from: number;
  to: number;
  marks: readonly TerminalMark[];
  /** 一个汉字比两列窄多少。补上，表格的各列才对得齐。 */
  spacing: number;
  onOpen?: (place: FilePlace) => void;
  onUrl?: (url: string) => void;
}

function pieces({ line, from, to, marks, spacing, onOpen, onUrl }: Drawing): ReactNode {
  const { text, runs } = line;
  if (from >= to) return null;
  const here = linksOf(line).filter((link) => link.to > from && link.from < to && (link.kind === "url" || onOpen));
  const beyond = spacing > 0 && BEYOND.test(text.slice(from, to));
  if (!runs && !marks.length && !here.length && !beyond) return text.slice(from, to);

  const cuts = new Set([from, to]);
  const cut = (at: number) => { if (at > from && at < to) cuts.add(at); };
  for (const run of runs ?? []) cut(run.end);
  for (const part of [...marks, ...here]) { cut(part.from); cut(part.to); }
  const wides = new Set<number>();
  if (beyond) {
    let wide = false;
    for (let at = from; at < to;) {
      const code = text.codePointAt(at)!;
      const size = cells(code);
      const now: boolean = size ? size === 2 : wide;
      if (now !== wide) { cut(at); wide = now; }
      if (now) wides.add(at);
      at += code > 0xffff ? 2 : 1;
    }
  }

  const stops = [...cuts].sort((a, b) => a - b);
  const parts: ReactNode[] = [];
  let run = 0;
  let link: TextLink | undefined;
  let inside: ReactNode[] = [];
  const close = () => {
    if (!link) return;
    const at = link;
    parts.push(at.kind === "url" ? (
      <a key={`l${at.from}`} className="du-developer-link" href={at.url} target="_blank" rel="noreferrer" tabIndex={-1} title={at.url} draggable={false}
        onClick={onUrl && ((event) => { event.preventDefault(); onUrl(at.url); })}>{inside}</a>
    ) : <button key={`l${at.from}`} type="button" className="du-developer-link" tabIndex={-1} onClick={() => onOpen?.(at.place)}>{inside}</button>);
    link = undefined;
    inside = [];
  };
  for (let index = 0; index + 1 < stops.length; index++) {
    const start = stops[index];
    while (runs?.[run] && runs[run].end <= start) run++;
    if (link && start >= link.to) close();
    link ??= here.find((one) => one.from <= start && one.to > start);
    const style = runs?.[run]?.style;
    const names = marks.filter((mark) => mark.from <= start && mark.to > start).map(({ kind }) => kind).join(" ");
    const look = style && lookOf(style);
    const css = wides.has(start) ? { ...look, letterSpacing: spacing } : look;
    const piece = text.slice(start, stops[index + 1]);
    (link ? inside : parts).push(css || names ? <span key={start} style={css} data-mark={names || undefined}>{piece}</span> : piece);
  }
  close();
  return parts;
}

export interface TerminalLineRowProps extends Drawing {
  /** 画面上的第几行，按它找元素。 */
  row: number;
  /** 这一行原先是什么样，变了才重画。 */
  edition: number;
  /** 选区越过了行尾，换行也选上了。 */
  through: boolean;
  aimed: boolean;
  /** 行号，从 1 起，含已经丢掉的行。不给就不写。 */
  number?: number;
  times: boolean;
  /** 折叠组的标题行。 */
  group?: string;
  closed?: boolean;
  /** 收起了几行。 */
  count?: number;
  onTurn: (line: number) => void;
  at: number;
}

const sameMarks = (a: readonly TerminalMark[], b: readonly TerminalMark[]) =>
  a.length === b.length && a.every((mark, index) => mark.from === b[index].from && mark.to === b[index].to && mark.kind === b[index].kind);

export const TerminalLineRow = memo(function TerminalLineRow(props: TerminalLineRowProps) {
  const { line, from, group, number, times, closed } = props;
  const words = useWords();
  if (line.gap) return <div className="du-developer-row du-developer-term-lost" data-row={props.row} data-du-skip="">{words.lostHere}</div>;
  const severity = line.stream === "input" || line.stream === "system" ? null : severityOf(line.text);
  return (
    <div className={cx("du-developer-row", "du-developer-term-row")} data-row={props.row} data-stream={line.stream} data-severity={severity ?? undefined}
      data-more={from ? "" : undefined} data-through={props.through || undefined} data-aimed={props.aimed || undefined}>
      <span className="du-developer-gutter" aria-hidden="true">
        {number !== undefined && <span className="du-developer-number">{from ? "" : number}</span>}
        {times && <span className="du-developer-term-time">{line.time !== undefined && !from ? clock(line.time) : ""}</span>}
      </span>
      {!from && line.stream === "input" && <span className="du-developer-term-prompt" aria-hidden="true">❯</span>}
      {!from && line.stream === "error" && <span className="du-foundation-hidden">{words.standardError}</span>}
      {group === undefined ? <span className="du-developer-text">{pieces(props)}</span> : (
        <button type="button" className="du-developer-term-group" aria-expanded={!closed} onClick={() => props.onTurn(props.at)}>
          <span aria-hidden="true">{closed ? "▸" : "▾"}</span>{group || words.unnamedGroup}{closed && <small>{words.lineCount(props.count ?? 0)}</small>}
        </button>
      )}
    </div>
  );
}, (a, b) => (Object.keys(b) as (keyof TerminalLineRowProps)[]).every((name) => name === "marks" ? sameMarks(a.marks, b.marks) : a[name] === b[name]));
