/** 终端长输出：跟着新行走，能找、能只看匹配行、能在错误之间跳，几十万行也只画眼前的。 */
import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { useImperativeHandle, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore, type CSSProperties, type KeyboardEvent, type ReactNode, type Ref } from "react";
import { announce } from "../../foundation/announce.ts";
import { Button, CopyButton, IconButton } from "../../foundation/button.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { cx, isComposing } from "../../foundation/utils.ts";
import type { FilePlace } from "../core/paths.ts";
import { TerminalReading, type TerminalFilter, type TerminalReadingOptions } from "../core/terminal-reading.ts";
import { TerminalBuffer } from "../core/terminal.ts";
import type { DeveloperSize } from "../core/text.ts";
import { typing, useControlled } from "../hooks/basics.ts";
import { FindBar } from "../parts/find.tsx";
import { Ruler, type RulerMark } from "../parts/ruler.tsx";
import { useWords } from "../words.ts";
import { TerminalText } from "./TerminalText.tsx";
import "../styles/base.css";
import type { MenuEntry } from "../../navigation/overlay/Menu.tsx";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Empty } from "../../foundation/empty.tsx";
import "../styles/terminal.css";

export type TerminalState = "idle" | "running" | "done" | "failed" | "stopped";

export interface TerminalViewHandle {
  focus: () => void;
  toEnd: () => void;
  /** 滚到第几行，从 1 起，含已丢掉的。 */
  reveal: (line: number) => void;
  find: (text?: string) => void;
}

interface TerminalSource {
  /** 还在增长的输出。`buffer` 和 `text` 给一个。 */
  buffer?: TerminalBuffer;
  /** 整段输出，可带控制序列。接着变长时只读多出来的那一截。 */
  text?: string;
  /** `text` 前面已经放掉了多少个字符。来源只留末尾一截时给它，才接得上。 */
  start?: number;
}

export interface TerminalViewProps extends TerminalSource {
  /** 读到哪里由外面留着，离开这一页再回来还在原处，见 `useTerminalReading`。 */
  reading?: TerminalReading;
  title?: ReactNode;
  /** 跑的是哪一条命令，用等宽字写在标题处。 */
  command?: string;
  state?: TerminalState;
  /** 代替 `state` 的说法，例如带上退出码。 */
  status?: ReactNode;
  size?: DeveloperSize;
  variant?: "frame" | "bare";
  /** `over` 平时不占地方，指上去或用键盘走进来时才浮在右上角。 */
  toolbar?: boolean | "over";
  /** 高度随内容长到最多这么多行，再长就滚，也可以展开；不给就填满容器。 */
  fit?: number;
  lineNumbers?: boolean;
  timestamps?: boolean;
  defaultTimestamps?: boolean;
  onTimestampsChange?: (shown: boolean) => void;
  /** 长行折下来，默认折。 */
  defaultWrap?: boolean;
  /** 一开始就停在末尾跟着走，默认是。从头读起的文件给 false。 */
  defaultFollow?: boolean;
  /** 给了，文件位置就能点。 */
  onOpenFile?: (place: FilePlace) => void;
  /** 不给就在浏览器里打开。 */
  onOpenUrl?: (url: string) => void;
  /** 给了 `buffer` 时不写也能清空。 */
  onClear?: () => void;
  onExport?: (text: string) => void;
  /** 前面还有没载入的输出。 */
  earlier?: { count?: number; busy?: boolean; onLoad: () => void };
  onStop?: () => void | Promise<unknown>;
  extras?: ReactNode;
  /** 输出下面的一行，例如 `CommandInput`。 */
  foot?: ReactNode;
  emptyLabel?: string;
  emptyHint?: ReactNode;
  label?: string;
  className?: string;
  style?: CSSProperties;
  ref?: Ref<TerminalViewHandle>;
}

const none = () => () => undefined;

/** 跟着一段不断写入的输出重画，返回它变到了第几次。 */
export function useTerminalBuffer(buffer: TerminalBuffer | undefined): number {
  const read = () => buffer?.version ?? 0;
  return useSyncExternalStore(buffer?.subscribe ?? none, read, read);
}

/** 读一份输出的位置、选区与查找。`given` 是外面已经留着的那一个，给了就用它。 */
export function useTerminalReading({ buffer, text, start }: TerminalSource, options?: TerminalReadingOptions, given?: TerminalReading): TerminalReading {
  const make = () => {
    const made = new TerminalReading(buffer, options);
    if (text !== undefined) made.feed(text, start);
    return made;
  };
  const [own, setOwn] = useState(() => given ?? make());
  let reading = given ?? own;
  if (!given && buffer && own.buffer !== buffer) setOwn(reading = make());
  useLayoutEffect(() => { if (text !== undefined) reading.feed(text, start); }, [reading, text, start]);
  return reading;
}

export function TerminalView(props: TerminalViewProps) {
  const {
    title, command, state = "idle", status, size = "medium", variant = "frame", toolbar = true, fit, lineNumbers = false, onOpenFile, onOpenUrl,
    onExport, earlier, onStop, extras, foot, emptyLabel, emptyHint, label, className, style, ref,
  } = props;
  const words = useWords();
  const reading = useTerminalReading(props, { follow: props.defaultFollow, wrap: props.defaultWrap }, props.reading);
  useSyncExternalStore(reading.subscribe, reading.snapshot, reading.snapshot);
  const [timesOn, setTimes] = useControlled(props.timestamps, props.defaultTimestamps ?? false, props.onTimestampsChange);
  const frame = useRef<HTMLElement>(null);
  const { buffer, rows, finder, problems, finding, following, unread, expanded, wrap, filter } = reading;
  const { count, empty } = buffer;
  const times = timesOn && buffer.timed;
  const running = state === "running";
  const said = label ?? command ?? (typeof title === "string" ? title : words.output);

  const focus = () => frame.current?.querySelector<HTMLElement>("pre")?.focus({ preventScroll: true });
  const openFind = (seed?: string) => reading.find(true, seed);
  const closeFind = () => { reading.find(false); focus(); };
  const step = (way: 1 | -1) => announce(words.problemAt(reading.stepProblem(way), problems.length));
  useImperativeHandle(ref, () => ({
    focus, toEnd: () => reading.follow(true), reveal: (line) => reading.go(line - 1), find: (text) => reading.find(true, text),
  }), [reading]);

  const press = (event: KeyboardEvent) => {
    if (isComposing(event) || typing(event.target)) return;
    const mod = (event.ctrlKey || event.metaKey) && !event.altKey;
    const key = event.key.toLowerCase();
    if (empty) return;
    if (mod && key === "f") openFind();
    else if (event.key === "F3" || (mod && key === "g")) { if (finding) reading.step(event.shiftKey ? -1 : 1); else openFind(); }
    else if (event.altKey && !event.ctrlKey && !event.metaKey && event.code === "KeyZ") reading.setWrap(!wrap);
    else if (event.key === "Escape" && finding) closeFind();
    else return;
    event.preventDefault();
    event.stopPropagation();
  };

  const marks = useMemo(() => {
    const place = (line: number) => rows.rowOf(line) - rows.top;
    const all: RulerMark[] = problems.map((line) => ({ row: place(line), tone: "error" as const }));
    if (finding) for (const match of finder.matches) all.push({ row: place(match.line), tone: "found" });
    return all;
  }, [reading, problems, finding, finder.matches, buffer.version, rows.width, rows.count, filter]);

  // 几行就看得完的，留一个复制就够。
  const long = !fit || reading.foot > 0 || count > 8 || expanded || finding;
  const copyLabel = reading.span ? words.copySelected : words.copyAll;
  const copying = <CopyButton size={toolbar === "over" ? "xs" : "sm"} value={() => reading.text(reading.span)} label={copyLabel} disabled={empty} />;
  const searching = <IconButton size={toolbar === "over" ? "xs" : "sm"} icon="search" label={words.findInOutput} shortcut="mod+f" pressed={finding} onClick={() => finding ? closeFind() : openFind()} />;
  const growing = !!fit && (reading.foot > 0 || expanded)
    && <IconButton size={toolbar === "over" ? "xs" : "sm"} icon={expanded ? "shrink" : "expand"} label={expanded ? words.collapse : words.expandOutput} onClick={() => reading.expand(!expanded)} />;
  const only = (id: string, name: string, one: TerminalFilter): MenuEntry => ({ id, label: name, checked: filter === one, onSelect: () => reading.show(filter === one ? "all" : one) });
  const clear = props.onClear ?? (props.buffer ? () => buffer.clear() : undefined);
  const options = (): MenuEntryList => [
    { id: "wrap", label: words.wrap, shortcut: "alt+z", checked: wrap, onSelect: () => reading.setWrap(!wrap) },
    ...(buffer.timed ? [{ id: "times", label: words.timestamps, checked: times, onSelect: () => setTimes(!timesOn) }] : []),
    { type: "separator" },
    only("problems", words.onlyProblems, "problems"),
    ...(buffer.split ? [only("stream", words.onlyErrorStream, "error-stream")] : []),
    ...(onExport || clear ? [{ type: "separator" as const }] : []),
    ...(onExport ? [{ id: "export", label: words.exportOutput, icon: "download" as const, onSelect: () => onExport(reading.text()) }] : []),
    ...(clear ? [{ id: "clear", label: words.clearOutput, icon: "trash" as const, onSelect: () => { clear(); reading.follow(true); } }] : []),
  ];
  const stands = status ?? (state === "idle" ? undefined : words.terminalStates[state]);
  const picked = reading.span && reading.span.to.line - reading.span.from.line + (reading.span.to.at ? 1 : 0);
  const missing = buffer.cut ? words.droppedLines() : buffer.first ? words.droppedLines(buffer.first) : undefined;

  return (
    <section
      ref={frame} className={cx("du-developer-frame", "du-developer-terminal", className)} data-size={size} data-variant={variant} data-wrap={wrap || undefined}
      data-fit={fit ? (expanded ? "whole" : "") : undefined} style={{ "--du-developer-fit": fit, ...style } as CSSProperties} aria-label={said} onKeyDown={press}
    >
      {toolbar === true && (
        <header className="du-developer-toolbar">
          <div className="du-developer-title">
            {running ? <Spinner size="sm" /> : <Icon name={state === "failed" ? "failure" : state === "done" ? "success" : "terminal"} size="md" />}
            {title && <strong className="du-developer-term-title">{title}</strong>}
            {command && <code className="du-developer-term-title" title={command}>{command}</code>}
            <span className="du-developer-meta du-developer-term-state" role="status">{stands}</span>
            {!empty && <span className="du-developer-meta">{stands && "· "}{picked && picked > 1 ? words.pickedLines(picked) : words.lineCount(buffer.end)}</span>}
          </div>
          <div className="du-developer-tools">
            {problems.length > 0 && long && (
              <span className="du-developer-stepper" data-tone="error">
                <IconButton size="sm" icon="chevronUp" label={words.previousProblem} shortcut="shift+e" onClick={() => step(-1)} />
                <button type="button" onClick={() => step(1)}>{words.problemCount(problems.length)}</button>
                <IconButton size="sm" icon="chevronDown" label={words.nextProblem} shortcut="e" onClick={() => step(1)} />
              </span>
            )}
            {!empty && <>{long && searching}{copying}{growing}{long && <MenuButton label={words.viewOptions} entries={options()} />}</>}
            {extras}
            {onStop && running && <Button size="sm" tone="danger" icon="stop" action={onStop}>{words.stop}</Button>}
          </div>
        </header>
      )}
      {finding && (
        <FindBar
          find={{ query: finder.query, at: reading.position, asked: reading.asked, change: (part) => reading.ask(part) }}
          result={{ matches: finder.matches, capped: finder.capped, problem: finder.problem }}
          onStep={(way) => reading.step(way)} onClose={closeFind} placeholder={words.findInOutput}
        >
          <IconButton size="xs" icon="filter" label={words.onlyMatches} pressed={reading.onlyMatches} onClick={() => reading.showMatches(!reading.onlyMatches)} />
        </FindBar>
      )}
      {filter !== "all" && (
        <div className="du-developer-notice">
          <Icon name="filter" size="sm" /><span>{filter === "problems" ? words.onlyProblems : words.onlyErrorStream}</span>
          <Button size="xs" variant="ghost" onClick={() => reading.show("all")}>{words.showEverything}</Button>
        </div>
      )}
      {!empty && (earlier || missing) && (
        <div className="du-developer-term-earlier">
          {earlier ? <Button size="xs" variant="ghost" busy={earlier.busy} onClick={earlier.onLoad}>{words.loadEarlier(earlier.count)}</Button> : <span>{missing}</span>}
        </div>
      )}
      {empty ? (
        <Empty icon={running ? undefined : "terminal"} busy={running} title={emptyLabel ?? (running ? words.waitingOutput : words.noOutput)} description={emptyHint} />
      ) : (
        <div className="du-developer-body">
          <TerminalText reading={reading} label={said} lineNumbers={lineNumbers} times={times} onOpenFile={onOpenFile} onOpenUrl={onOpenUrl} />
          <Ruler count={rows.count} marks={marks} onJump={(index) => reading.goRow(index)} />
          {rows.count === 0 && <div className="du-developer-term-none">{words.nothingLeft}</div>}
          {toolbar === "over" && <div className="du-developer-tools du-developer-term-over">{long && searching}{copying}{growing}</div>}
          {!following && (running || unread > 0) && (
            <button type="button" className="du-developer-to-end" onClick={() => reading.follow(true)}>
              <Icon name="arrowDown" size="sm" />{unread ? words.newLines(unread) : words.toEnd}
            </button>
          )}
        </div>
      )}
      {foot}
    </section>
  );
}
