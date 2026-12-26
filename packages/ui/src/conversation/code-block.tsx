// Code, what a terminal said and what changed in a file, as developer draws them, in the shapes a conversation hands them over.
import { memo, useMemo, useRef, type ReactNode } from "react";
import { CodeBlock as Code, DiffFile, DiffStat, DiffView as Lines, placeText, splitLines, TerminalView as Terminal, type DiffViewHandle, type TerminalViewHandle } from "../developer/index.ts";
import { CopyButton, IconButton } from "../foundation/button.tsx";
import { fold } from "../foundation/search.ts";
import { useSize } from "./core/hooks";
import { useBrought, useSought, useUncovered } from "./core/seek";
import { filesOf, linesOfFiles } from "./core/text";
import { useWords } from "./provider";
import type { ConversationHandlers, ConversationSize, DiffText } from "./types";
import "./base.css";
import "./code-block.css";
import "./tool-card.css";

export interface CodeBlockProps {
  code: string;
  language?: string;
  /** 代码出自哪个文件。没写语言时按它的扩展名上色。 */
  path?: string;
  /** 显示在顶栏，代替文件名和语言名。 */
  title?: ReactNode;
  /** 还在写。写完之前不折叠。 */
  live?: boolean;
  /** 先显示多少行，其余收起。 */
  most?: number;
  size?: ConversationSize;
}

export const CodeBlock = memo(function CodeBlock({ code, language, path, title, live, most = 28, size }: CodeBlockProps) {
  const words = useWords(), scale = useSize(size), whole = useUncovered(({ row }) => splitLines(code).slice(most).some(line => line.includes(row)));
  if (language && /^(?:diff|patch)$/i.test(language)) return <DiffView diff={{ type: "diff", patch: code, path }} size={scale} />;
  return <Code key={whole ? "whole" : "cut"} defaultOpen={whole} value={code} language={language || undefined} path={path} title={title ?? (language || path ? undefined : words.code.plain)} streaming={live} collapseAfter={most} size={scale} />;
});

/** 输出和改动比正文小一档，一行里放得下更多。 */
const smaller = (size: ConversationSize): ConversationSize => size === "lg" ? "md" : "sm";

export interface TerminalViewProps {
  text: string;
  command?: string;
  /** 跟着新输出往下走。 */
  live?: boolean;
  omitted?: number;
  /** 最多占多少行高，再长就在里面滚。 */
  most?: number;
  size?: ConversationSize;
  /** 给了，输出里的文件位置就能按。网址不给也能打开。 */
  onOpenLink?: ConversationHandlers["onOpenLink"];
  /** 顶上那行命令是一条内容里的哪一部分，查找靠它找过来。 */
  commandPart?: string;
}

/** 终端输出。总让末尾可见，因为结果写在末尾。 */
export const TerminalView = memo(function TerminalView({ text, command, live, omitted = 0, most = 16, size, onOpenLink, commandPart }: TerminalViewProps) {
  const view = useRef<TerminalViewHandle>(null);
  useBrought(useSought(), ({ line }) => view.current?.reveal(line + 1));
  const words = useWords(), scale = useSize(size), openFile = useMemo(() => onOpenLink && ((place: Parameters<typeof placeText>[0]) => onOpenLink(placeText(place))), [onOpenLink]);
  return <figure className="du-conversation-terminal">
    {command && <figcaption><span aria-hidden="true">$</span><code data-part={commandPart}>{command}</code><CopyButton size="xs" value={command} /></figcaption>}
    {omitted > 0 && <p>{words.omitted(omitted)}</p>}
    {text || live ? <Terminal ref={view} text={text} state={live ? "running" : "idle"} label={command ?? words.tools.output} variant="bare" toolbar="over" fit={most} size={smaller(scale)} onOpenFile={openFile} onOpenLink={onOpenLink} />
      : <p>{words.tools.noOutput}</p>}
  </figure>;
});

export const Delta = ({ added, removed }: { added: number; removed: number }) => added || removed ? <DiffStat additions={added} deletions={removed} className="du-conversation-delta" /> : null;

export interface DiffViewProps {
  diff: DiffText;
  /** 每个文件最多占多少行高，再长就在里面滚。 */
  most?: number;
  size?: ConversationSize;
  onOpen?: (path: string) => void;
}

export const DiffView = memo(function DiffView({ diff, most = 24, size, onOpen }: DiffViewProps) {
  const words = useWords(), scale = useSize(size), shared = { fit: most, size: smaller(scale) };
  const { patch, before, after, path } = diff, files = useMemo(() => filesOf({ type: "diff", patch, before, after, path }), [patch, before, after, path]);
  const sought = useSought(), views = useRef(new Map<string, DiffViewHandle>()), heavy = useRef(new Set<string>());
  // Counted from the top when the change stands by itself. Inside someone's words it is told by what the line says.
  const line = useMemo(() => {
    if (!sought) return;
    const lines = linesOfFiles(files), found = sought.part.includes("/output/") ? lines[sought.line] : lines.find(({ text }) => sought.row.includes(text) && fold(text).includes(sought.text)), file = found && files[found.file];
    return file && { id: file.id, at: { side: found.side, line: found.line } };
  }, [sought, files]);
  if (line) heavy.current.add(line.id);
  useBrought(line && sought, () => views.current.get(line!.id)?.reveal(line!.at));
  const viewOf = (id: string) => (view: DiffViewHandle | null) => { if (view) views.current.set(id, view); else views.current.delete(id); };
  // A patch no line of which can be read is still what the agent handed over.
  if (!files.length) return patch ? <Code value={patch} language="diff" size={smaller(scale)} /> : null;
  return <div className="du-conversation-diff">
    {files.map(file => file.path ? <DiffFile key={file.id} ref={viewOf(file.id)} opened={heavy.current.has(file.id) || undefined} file={file} {...shared} onOpenFile={onOpen && (() => onOpen(file.path))}
      end={onOpen && <IconButton size="xs" icon="external" label={words.tools.file} onClick={() => onOpen(file.path)} />} /> : <Lines key={file.id} ref={viewOf(file.id)} file={file} {...shared} />)}
  </div>;
});
