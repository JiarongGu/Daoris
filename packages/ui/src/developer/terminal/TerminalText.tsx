/** 输出本身：只画眼前的行，人在底部时跟着新的走，选择与复制按全部文字算，不管那几行画没画出来。它不会自己抢焦点。 */
import { useCallback, useEffect, useLayoutEffect, useRef, useState, type CSSProperties, type KeyboardEvent, type MouseEvent } from "react";
import { announce } from "../../foundation/announce.ts";
import { useCopy } from "../../foundation/hooks.ts";
import { useWords as useSharedWords } from "../../foundation/words.tsx";
import type { FilePlace } from "../core/paths.ts";
import type { TerminalReading } from "../core/terminal-reading.ts";
import { before, type TerminalPlace, type TerminalSpan } from "../core/terminal-rows.ts";
import type { MenuPlace } from "../../navigation/overlay/Menu.tsx";
import { useWords } from "../words.ts";
import { TerminalLineRow } from "./TerminalLineRow.tsx";
import "../styles/base.css";
import { MenuAt, type MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import "../styles/terminal.css";

/** 一行里前 `count` 个字在画面上到哪里为止。 */
function edgeOf(text: Element, count: number): number {
  const walker = document.createTreeWalker(text, NodeFilter.SHOW_TEXT);
  let node = walker.nextNode() as Text | null;
  if (!node || !count) return text.getBoundingClientRect().left;
  const range = document.createRange();
  range.setStart(node, 0);
  let rest = count;
  while (rest > node.length) {
    const next = walker.nextNode() as Text | null;
    if (!next) { rest = node.length; break; }
    rest -= node.length;
    node = next;
  }
  range.setEnd(node, rest);
  return range.getBoundingClientRect().right;
}

/** 横坐标落在第几个字前面，取离得近的一边。 */
function nearest(text: Element, x: number): number {
  const { length } = text.textContent;
  let low = 0;
  let high = length;
  while (low < high) {
    const middle = (low + high) >> 1;
    if (edgeOf(text, middle + 1) <= x) low = middle + 1;
    else high = middle;
  }
  return low < length && x - edgeOf(text, low) > edgeOf(text, low + 1) - x ? low + 1 : low;
}

const MOVES = new Set(["ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown", "Home", "End"]);

export function TerminalText({ reading, label, lineNumbers, times, onOpenFile, onOpenLink }: {
  reading: TerminalReading; label: string; lineNumbers: boolean; times: boolean; onOpenFile?: (place: FilePlace) => void; onOpenLink?: (url: string) => void;
}) {
  const words = useWords();
  const { copied, copyFailed } = useSharedWords();
  const { copy } = useCopy();
  const area = useRef<HTMLPreElement>(null);
  const canvas = useRef<HTMLDivElement>(null);
  const drawn = useRef<HTMLDivElement>(null);
  const probe = useRef<HTMLDivElement>(null);
  const release = useRef<() => void>(undefined);
  const widest = useRef(0);
  const [menu, setMenu] = useState<{ anchor: MenuPlace; place: TerminalPlace } | null>(null);
  const closeMenu = useCallback(() => setMenu(null), []);
  const turn = useCallback((line: number) => reading.turn(line), [reading]);
  const { room, rows, buffer, wrap, open } = reading;
  const digits = lineNumbers ? Math.max(2, String(buffer.end).length) : 0;

  /* ---------- 大小与位置 ---------- */

  const measure = useCallback(() => {
    const el = area.current!;
    const sample = probe.current!.lastElementChild!;
    const [narrow, wide] = [...sample.children].map((child) => child.getBoundingClientRect().width);
    // 没显示出来时没有大小，等回来再量。
    if (!el.clientWidth || !narrow) return;
    const column = narrow / 20;
    const start = sample.getBoundingClientRect().left - canvas.current!.getBoundingClientRect().left;
    reading.measure({
      width: el.clientWidth, height: el.clientHeight, row: probe.current!.getBoundingClientRect().height, column, wide: wide / 10,
      edge: parseFloat(getComputedStyle(el).paddingTop),
    }, Math.floor((el.clientWidth - start - parseFloat(getComputedStyle(probe.current!).paddingRight)) / column));
  }, [reading]);
  useLayoutEffect(() => {
    // 新的一块地方，还没放到哪里过。
    reading.placed = -1;
    widest.current = 0;
    const watch = new ResizeObserver(measure);
    watch.observe(area.current!);
    watch.observe(probe.current!.lastElementChild!.firstElementChild!);
    return () => watch.disconnect();
  }, [reading, measure]);
  useLayoutEffect(measure, [measure, digits, times, open]);
  // 新写的画好以后，再贴到底，或留在原处。
  useLayoutEffect(() => {
    const el = area.current!;
    if (!reading.room.row) return;
    // 不折行时宽度只增不减，横向滚动条不来回伸缩。
    widest.current = wrap ? 0 : Math.max(widest.current, drawn.current!.offsetWidth);
    canvas.current!.style.minWidth = widest.current ? `${widest.current}px` : "";
    const most = el.scrollHeight - el.clientHeight;
    const { placed, following, top } = reading;
    // 人刚滚过，说这件事的事件还没到。这时来的新行不把人拽回去。
    if (placed >= 0 && placed <= most && Math.abs(el.scrollTop - placed) >= 1 && (following || Math.abs(top - placed) < 1)) return;
    const target = following ? most : top;
    if (Math.abs(el.scrollTop - target) >= 1) el.scrollTop = target;
    reading.placed = el.scrollTop;
  });
  // 找到的那一处在很长的一行里，横着也要滚过去。
  const { current } = reading;
  useLayoutEffect(() => {
    const el = area.current!;
    const mark = current && drawn.current!.querySelector('[data-mark~="current"]')?.getBoundingClientRect();
    if (!mark || wrap) return;
    const box = el.getBoundingClientRect();
    if (mark.left < box.left + 40 || mark.right > box.right - 40) el.scrollLeft += mark.left - box.left - el.clientWidth / 3;
  }, [current, wrap]);
  useEffect(() => () => release.current?.(), []);

  /* ---------- 选择 ---------- */

  const placeAt = (x: number, y: number): TerminalPlace | undefined => {
    const number = rows.top + Math.floor((y - canvas.current!.getBoundingClientRect().top) / reading.room.row);
    const row = rows.at(number);
    if (!row) return undefined;
    if (number < rows.top || row.hidden) return { line: row.line, at: 0 };
    if (number >= rows.end) return { line: row.line, at: row.to };
    const { text } = buffer.line(row.line)!;
    const shown = drawn.current!.querySelector(`[data-row="${number}"] > .du-developer-text`);
    const at = Math.min(row.to, row.from + (shown ? nearest(shown, x) : 0));
    const code = text.charCodeAt(at);
    // 不把一个字劈成两半。
    return { line: row.line, at: code >= 0xdc00 && code <= 0xdfff ? at + 1 : at };
  };

  /** 告诉外面的滚动区这里正选着字，别把它从眼前带走。 */
  const tell = () => area.current?.dispatchEvent(new CustomEvent("du-pick", { bubbles: true, detail: !!reading.span }));

  const press = (event: MouseEvent<HTMLPreElement>) => {
    const el = area.current!;
    const box = el.getBoundingClientRect();
    const target = event.target as HTMLElement;
    if (event.button || event.clientX - box.left >= el.clientLeft + el.clientWidth || event.clientY - box.top >= el.clientTop + el.clientHeight) return;
    if (target.closest(".du-developer-term-group, .du-developer-term-hidden")) return;
    const start = placeAt(event.clientX, event.clientY);
    if (!start) return;
    document.getSelection()?.removeAllRanges();
    // 按两下选一个词，按三下或按在行号上选整行，拖着走也按词、按行接着选。
    const lines = event.detail > 2 || !!target.closest(".du-developer-gutter");
    const around = (place: TerminalPlace): TerminalSpan => lines ? reading.lineSpan(place.line) : event.detail === 2 ? reading.wordSpan(place) : { from: place, to: place };
    const anchor = event.shiftKey ? reading.selection?.anchor : undefined;
    const base = anchor ? { from: anchor, to: anchor } : around(start);
    const reach = (place: TerminalPlace) => {
      const to = around(place);
      if (before(to.from, base.from)) reading.select(base.to, to.from);
      else reading.select(base.from, to.to);
      tell();
    };
    reach(start);

    let x = event.clientX;
    let y = event.clientY;
    let frame = 0;
    const extend = () => {
      const { top, bottom } = el.getBoundingClientRect();
      const place = placeAt(x, Math.max(top + 1, Math.min(bottom - 1, y)));
      // 正在选的字不动，新来的写在它下面。
      if (reading.following) reading.follow(false, true);
      if (place) reach(place);
      // 拖出了边，就在指针下面接着滚。
      const past = y < top ? y - top : y > bottom ? y - bottom : 0;
      if (past) {
        el.scrollTop += Math.sign(past) * Math.min(reading.room.row * 3, Math.max(2, Math.abs(past) / 4));
        reading.scrolled(el.scrollTop);
      }
      frame = past ? requestAnimationFrame(extend) : 0;
    };
    const move = (moved: globalThis.MouseEvent) => {
      if (Math.abs(moved.clientX - event.clientX) + Math.abs(moved.clientY - event.clientY) < 3 && x === event.clientX && y === event.clientY) return;
      x = moved.clientX;
      y = moved.clientY;
      cancelAnimationFrame(frame);
      extend();
    };
    release.current?.();
    release.current = () => {
      cancelAnimationFrame(frame);
      window.removeEventListener("mousemove", move);
      window.removeEventListener("mouseup", end);
      release.current = undefined;
    };
    const end = () => release.current?.();
    window.addEventListener("mousemove", move);
    window.addEventListener("mouseup", end);
  };

  const keys = (event: KeyboardEvent<HTMLPreElement>) => {
    const mod = (event.ctrlKey || event.metaKey) && !event.altKey;
    const key = event.key.toLowerCase();
    if (mod && key === "a") reading.selectAll();
    else if (mod && key === "c" && reading.span) void copy(reading.text(reading.span)).then((done) => announce(done ? copied : copyFailed, done ? "polite" : "assertive"));
    else if (event.shiftKey && !mod && MOVES.has(event.key)) reading.extend(event.key);
    else if (event.key === "Escape" && reading.span) reading.select();
    else if (!mod && !event.altKey && key === "e" && reading.problems.length) announce(words.problemAt(reading.stepProblem(event.shiftKey ? -1 : 1), reading.problems.length));
    else return;
    tell();
    event.preventDefault();
    event.stopPropagation();
  };

  /* ---------- 菜单 ---------- */

  const items = ({ line }: TerminalPlace): MenuEntryList => {
    const { span } = reading;
    const text = buffer.line(line)?.text ?? "";
    const seed = span && span.from.line === span.to.line ? reading.text(span) : text.trim().slice(0, 120);
    return [
      { id: "copy", label: span ? words.copySelected : words.copyLine, icon: "copy", shortcut: "mod+c", onSelect: () => void copy(span ? reading.text(span) : text) },
      { id: "all", label: words.copyAll, onSelect: () => void copy(reading.text()) },
      { type: "separator" },
      { id: "find", label: words.findSame, icon: "search", disabled: !seed, onSelect: () => reading.find(true, seed) },
      ...(reading.filtering ? [{ id: "context", label: words.showInContext, icon: "unfold" as const, onSelect: () => { if (reading.onlyMatches) reading.showMatches(false); reading.show("all"); reading.go(line); } }] : []),
    ];
  };

  /* ---------- 画 ---------- */

  const [from, to] = reading.visible;
  const { span } = reading;
  const spacing = Math.max(0, room.column * 2 - room.wide);
  const css = { "--du-developer-digits": digits, "--du-developer-tab": 8 } as CSSProperties;
  const gutter = (
    <span className="du-developer-gutter" aria-hidden="true">
      {lineNumbers && <span className="du-developer-number" />}{times && <span className="du-developer-term-time">{"\u00a0".repeat(8)}</span>}
    </span>
  );
  return (
    <>
      <pre
        ref={area} className="du-developer-scroller" role="region" aria-label={label} tabIndex={0} style={css}
        onScroll={(event) => reading.scrolled(event.currentTarget.scrollTop)} onMouseDown={press} onKeyDown={keys}
        onClickCapture={(event) => { if (reading.span && (event.target as HTMLElement).closest(".du-developer-link")) { event.preventDefault(); event.stopPropagation(); } }}
        onCopy={(event) => {
          if (!reading.span) return;
          event.clipboardData.setData("text/plain", reading.text(reading.span));
          event.preventDefault();
        }}
        onContextMenu={(event) => {
          const place = placeAt(event.clientX, event.clientY);
          if (!place || (event.target as HTMLElement).closest("a")) return;
          event.preventDefault();
          setMenu({ anchor: { x: event.clientX, y: event.clientY }, place });
        }}
      >
        <div ref={canvas} className="du-developer-list" style={room.row ? { height: rows.count * room.row } : undefined}>
          <div ref={drawn} className="du-developer-window" style={room.row ? { transform: `translateY(${(from - rows.top) * room.row}px)` } : { position: "static" }}>
            {Array.from({ length: Math.max(0, to - from) }, (_, index) => {
              const number = from + index;
              const row = rows.at(number)!;
              if (row.hidden) return (
                <div key={number} className="du-developer-row du-developer-term-hidden" data-row={number} data-du-skip="">
                  <button type="button" onClick={() => reading.open(row.line)}>{words.hiddenLines(row.hidden)}</button>
                </div>
              );
              const line = buffer.line(row.line)!;
              const group = reading.groups.length && !row.from && !reading.filtering ? reading.groups.find((one) => one.line === row.line) : undefined;
              return (
                <TerminalLineRow
                  key={number} row={number} at={row.line} line={line} edition={line.edition} from={row.from} to={row.to} marks={reading.marks(row)} spacing={spacing}
                  through={!!span && row.to >= line.text.length && span.from.line <= row.line && span.to.line > row.line} aimed={reading.aimed === row.line}
                  number={lineNumbers ? row.line + 1 : undefined} times={times} group={group?.title} closed={group && reading.isClosed(row.line)}
                  count={group && Math.min(group.end, buffer.end) - row.line - 1} onTurn={turn} onOpen={onOpenFile} onUrl={onOpenLink}
                />
              );
            })}
          </div>
          <div ref={probe} className="du-developer-row du-developer-term-row du-developer-term-probe" aria-hidden="true">{gutter}<span className="du-developer-text"><span /><span /></span></div>
        </div>
      </pre>
      {menu && <MenuAt at={menu.anchor} entries={items(menu.place)} label={words.lineActions} onClose={closeMenu} />}
    </>
  );
}
