// What an agent did. One act is one line that opens to what went in and what came out; a stretch of them is one line that counts them.
import { ChangeCount } from "../foundation/ChangeCount.tsx";
import { memo, useEffect, useId, useState, type ReactNode } from "react";
import { type IconName, Icon } from "../foundation/Icon.tsx";
import { IconButton, CopyButton } from "../foundation/Button.tsx";
import { useAction, useSize } from "./core/hooks";
import { joinFiles } from "./core/changed";
import { Part, useFoldable, useLeft } from "./core/Seek";
import { listOf, valuesOf } from "./core/text";
import { useRoving } from "../foundation/hooks.ts";
import { MessageCode, MessageDiff, MessageTerminal } from "./CodeBlock";
import { Problem } from "./parts/Bar";
import { Elapsed } from "./parts/Elapsed";
import { Fold } from "./parts/Fold";
import { StateMark } from "./parts/StateMark";
import { useWords } from "./ConversationProvider";
import { useReadingWords, type ReadingWords } from "./reading-words";
import type { ConversationHandlers, ConversationSize, ToolCallData, ToolKind, ToolOutput, WorkData } from "./types";
import type { ConversationWords } from "./words";
import "./base.css";
import "./reasoning.css";
import "./tool-card.css";

const icons: Record<ToolKind, IconName> = { read: "file", edit: "fileEdit", create: "filePlus", delete: "trash", command: "terminal", search: "search", web: "globe", agent: "people", tool: "tool" };
export const toolIcon = (kind: ToolKind) => icons[kind];

const onFiles = new Set<ToolKind>(["read", "edit", "create", "delete"]);

/** What an act was done to. A file is known by its name: that is read first, and where there is no room for both its folder gives way. In the page the path still stands
 * in one piece, so it is found and copied whole. Only a command keeps the letters of code. */
function Target({ call: { kind, target, line } }: { call: ToolCallData }) {
  if (!target) return null;
  const name = onFiles.has(kind) ? shortName(target) : target, folder = target.endsWith(name) ? target.slice(0, target.length - name.length) : "";
  return <>{folder && <span className="du-conversation-tool-folder" title={target}>{folder}</span>}<span className={kind === "command" ? "du-conversation-tool-name du-conversation-path" : "du-conversation-tool-name"} title={target}>{line && line > 0 ? `${name}:${line}` : name}</span></>;
}

/** 把动作写成话，随状态变化：正在读、读了、没读成。 */
export const actWords = (call: Pick<ToolCallData, "kind" | "name" | "state">, words: ConversationWords) => [words.tools.verbs[call.kind][call.state], call.kind === "tool" ? call.name : undefined].filter(Boolean).join(" ");

/** 工具收到的内容。成组的值按名字列出，其余原样显示。 */
export function ToolInput({ input, size }: { input: string | Record<string, unknown>; size?: ConversationSize }) {
  if (typeof input === "string") return <MessageCode code={input} most={14} size={size} />;
  return <dl className="du-conversation-tool-values">{valuesOf(input).map(([name, text]) => <div key={name}><dt>{name}</dt><dd data-long={text.includes("\n") || text.length > 160 || undefined}>{text}</dd></div>)}</dl>;
}

type OnTarget = (target: string) => void;

export function ToolOutputView({ output, live, command, commandPart, size, onOpenTarget, onOpenLink }: { output: ToolOutput; live?: boolean; command?: string; /** 命令那一行是哪一部分，查找靠它找过来。 */ commandPart?: string; size?: ConversationSize; onOpenTarget?: OnTarget; onOpenLink?: ConversationHandlers["onOpenLink"] }): ReactNode {
  const words = useWords();
  switch (output.type) {
    case "text": return output.text ? <>{(output.omitted ?? 0) > 0 && <p className="du-conversation-tool-note">{words.omitted(output.omitted!)}</p>}<MessageCode code={output.text} language={output.language} path={output.path} most={18} live={live} size={size} /></>
      : <p className="du-conversation-tool-note">{words.tools.noOutput}</p>;
    case "terminal": return <MessageTerminal text={output.text} command={command} commandPart={commandPart} live={live} omitted={output.omitted} size={size} onOpenLink={onOpenLink} />;
    case "diff": return <MessageDiff diff={output} size={size} onOpen={onOpenTarget} />;
    case "image": return <img className="du-conversation-tool-picture" src={output.src} alt={output.alt} loading="lazy" />;
    case "custom": return output.render();
    case "links": return <ul className="du-conversation-tool-links">{output.links.map((link, n) => /^https?:/i.test(link.url) && <li key={n}>
      <a href={link.url} target="_blank" rel="noreferrer noopener" onClick={event => { if (onOpenLink) { event.preventDefault(); onOpenLink(link.url); } }}><b>{link.title}</b><small>{link.url.replace(/^https?:\/\/(www\.)?/i, "").split("/")[0]}</small></a>{link.text && <p>{link.text}</p>}
    </li>)}</ul>;
    case "matches": {
      const files = new Map<string, typeof output.matches>();
      for (const match of output.matches) files.set(match.path, [...files.get(match.path) ?? [], match]);
      const rest = (output.total ?? 0) - output.matches.length;
      return <div className="du-conversation-tool-matches">{[...files].map(([path, matches]) => <section key={path}>
        <h6>{onOpenTarget ? <button type="button" className="du-conversation-path" title={words.tools.file} onClick={() => onOpenTarget(path)}>{path}</button> : <span className="du-conversation-path">{path}</span>}{matches.some(match => match.text) && <small>{words.tools.matches(matches.length)}</small>}</h6>
        {matches.map((match, n) => match.text !== undefined && <p key={n}>{match.line !== undefined && <span>{match.line}</span>}<code>{match.text}</code></p>)}
      </section>)}{rest > 0 && <p className="du-conversation-tool-note">{words.tools.moreMatches(rest)}</p>}</div>;
    }
  }
}

export interface ToolCardProps extends Pick<ConversationHandlers, "onStopCall" | "onRetryCall" | "onOpenTarget" | "onOpenLink"> {
  call: ToolCallData;
  /** `line` 是一组里的一行，`brief` 是会话流里单独的一行小字。这两种没有自己的边框。 */
  variant?: "card" | "line" | "brief";
  /** `brief` 也写出改了几行。别处不会再说这个文件时用。 */
  counted?: boolean;
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean) => void;
  size?: ConversationSize;
}

const outputs = ({ output }: ToolCallData) => listOf(output);
/** Whether a part belongs to a call. */
const ofCall = (part: string, id: string) => part === `call/${id}` || part.startsWith(`call/${id}/`);

/** 不用点开就能看出得到了多少：几行、几处、几条。 */
function yieldOf(call: ToolCallData, words: ConversationWords, reading: ReadingWords): string | undefined {
  if ((call.files ?? 0) > 1) return reading.among(call.files!);
  if (call.state !== "done" || call.delta) return;
  const output = outputs(call).at(-1);
  switch (output?.type) {
    case "matches": return words.tools.matches(output.total ?? output.matches.length);
    case "links": return reading.results(output.links.length);
    case "text": return call.kind === "read" && output.text ? reading.rows(output.text.replace(/\n$/, "").split("\n").length + (output.omitted ?? 0)) : undefined;
  }
}

export const ToolCard = memo(function ToolCard({ call, variant = "card", counted, open: held, defaultOpen = false, onOpenChange, size, onStopCall, onRetryCall, onOpenTarget, onOpenLink }: ToolCardProps) {
  const words = useWords(), reading = useReadingWords(), scale = useSize(size), id = useId(), own = `call/${call.id}`, stop = useAction(onStopCall), retry = useAction(onRetryCall);
  const { kind, target, state, error, exitCode, delta, startedAt, endedAt, input } = call, live = state === "running", out = outputs(call), command = kind === "command";
  // Its name and what went wrong are read without opening it. Gone to as a whole, it opens.
  const [open, turn] = useFoldable(own, ({ part, text }) => part === own ? !text : part !== `${own}/problem` && ofCall(part, call.id), held, defaultOpen, onOpenChange);
  // A command stands over its own output, so it is not said again as an input.
  const said = input !== undefined && !(command && out.some(({ type }) => type === "terminal")) && !(typeof input === "object" && !Object.keys(input).length);
  const more = said || out.length > 0 || state === "failed" && !!error && error.length > 120, failure = error ?? (state === "failed" && exitCode !== undefined ? words.tools.exit(exitCode) : state === "refused" ? words.tools.refused : undefined);
  const got = yieldOf(call, words, reading);
  const line = <>
    {(variant !== "brief" || state !== "done" && state !== "queued" && !live) && <span className="du-conversation-tool-icon">{variant === "card" || state === "done" || state === "queued" ? <Icon name={icons[kind]} /> : <StateMark state={state} size="md" />}</span>}
    <span className="du-conversation-tool-words" data-part={own}><span className={live ? "du-conversation-shimmer" : undefined}>{actWords(call, words)}</span><Target call={call} /></span>
    {got && <span className="du-conversation-tool-got">{got}</span>}{delta && (variant !== "brief" || counted) && <ChangeCount {...delta} />}{(variant !== "brief" || live) && <Elapsed from={startedAt} to={endedAt} live={live} />}
    {variant === "card" && state !== "done" && <StateMark state={state} />}
  </>;
  const brief = variant === "brief" || undefined;
  return <div className="du-conversation du-conversation-tool" data-variant={variant} data-state={state} data-size={scale} data-open={open && more || undefined}>
    <div className="du-conversation-tool-head">
      {more ? <button type="button" className="du-conversation-tool-line" data-brief={brief} aria-expanded={open} aria-controls={id} aria-label={words.list([actWords(call, words), ...target ? [target] : [], ...state === "done" ? [] : [state === "refused" ? words.tools.refused : words.states[state]]])}
        onClick={turn}>{line}<span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span></button> : <div className="du-conversation-tool-line" data-brief={brief}>{line}</div>}
      {live && onStopCall && <IconButton size="xs" icon="stop" label={words.stop} busy={stop.busy} onClick={() => void stop.run(call.id)} />}
      {(state === "failed" || state === "stopped") && onRetryCall && <IconButton size="xs" icon="refresh" label={words.retry} busy={retry.busy} onClick={() => void retry.run(call.id)} />}
      {target && onOpenTarget && !command && kind !== "search" && kind !== "agent" && state === "done" && kind !== "delete" && <IconButton size="xs" icon={kind === "web" ? "link" : "eye"} label={kind === "web" ? words.open : words.tools.file} className="du-conversation-tool-open" onClick={() => onOpenTarget(target, call.id)} />}
    </div>
    {failure && (state === "failed" || state === "refused" || state === "stopped") && <p className="du-conversation-tool-failure" data-part={`${own}/problem`} data-open={open || undefined}>{failure}</p>}
    <Problem>{stop.error ?? retry.error}</Problem>
    {more && <Fold open={open} id={id}><div className="du-conversation-tool-body">
      {said && <section><h5 data-du-skip>{words.tools.input}<CopyButton size="xs" value={() => typeof input === "string" ? input : JSON.stringify(input, null, 2)} /></h5><Part id={`${own}/input`}><ToolInput input={input!} size={scale} /></Part></section>}
      {out.map((output, n) => <Part as="section" id={`${own}/output/${n}`} key={n}>{said && n === 0 && <h5 data-du-skip>{words.tools.output}</h5>}
        <ToolOutputView output={output} size={scale} live={live && n === out.length - 1} command={command && output.type === "terminal" ? typeof input === "string" ? input : target : undefined} commandPart={`${own}/input`} onOpenTarget={onOpenTarget && (path => onOpenTarget(path, call.id))} onOpenLink={onOpenLink} /></Part>)}
    </div></Fold>}
  </div>;
});

// What was changed comes before what was only looked at, so the end of a line that is cut off is the part that matters least.
const order: ToolKind[] = ["edit", "create", "delete", "command", "agent", "tool", "read", "search", "web"];

const again = (one: ToolCallData, other: ToolCallData) => one.target !== undefined && one.kind === other.kind && one.name === other.name && one.target === other.target;

/** 没做成的分两种：到最后也没成的；后来把同一件事又做了一遍，做成了的。 */
export function troubleIn(calls: readonly ToolCallData[]): { standing: ToolCallData[]; retried: number } {
  const wrong = calls.filter(({ state }) => state === "failed" || state === "refused"), standing = wrong.filter(call => !calls.slice(calls.indexOf(call) + 1).some(later => later.state === "done" && again(call, later)));
  return { standing, retried: wrong.length - standing.length };
}

/** 把一段工作写成一句话，例如「改了 2 个文件，读了 6 个文件」。改动写在前面；同一个文件读两次只算一个；没成又重做成了的写在最后。 */
export function workSummary(calls: ToolCallData[], words: ConversationWords): string {
  // A command can run and fail. A failed edit cannot tell us that a file changed.
  const settled = calls.filter(({ state, kind }) => state === "done" || kind === "command" && state === "failed"), { retried } = troubleIn(calls);
  return words.list([...order.flatMap(kind => {
    const these = settled.filter(call => call.kind === kind), byFile = kind === "read" || kind === "edit" || kind === "create" || kind === "delete";
    if (kind === "tool" && these.length === 1 && these[0]!.name) return [actWords(these[0]!, words)];
    const count = byFile ? these.reduce((sum, { files = 1 }) => sum + files - 1, new Set(these.map(call => call.target ?? call.id)).size) : these.length;
    return count ? [words.tools.counted[kind](count)] : [];
  }), ...retried ? [words.tools.retried(retried)] : [], ...calls.some(call => call.state === "stopped") ? [words.states.stopped] : []]);
}

export interface WorkLineProps { said: string; failed?: number; open: boolean; controls?: string; onTurn: () => void; /** 正在做的那一步，代替那句话。 */ children?: ReactNode }

/** 一段过程收成的一行小字，箭头紧跟着说完的地方。改了几行跟着文件说，用了多久跟着一轮说，这里都不重复。 */
export function WorkLine({ said, failed = 0, open, controls, onTurn, children }: WorkLineProps) {
  const words = useWords();
  return <button type="button" className="du-conversation-tool-line" data-brief aria-expanded={open} aria-controls={controls} title={children ? undefined : said} onClick={onTurn}>
    {children || <span className="du-conversation-tool-words"><span>{said}</span></span>}
    {failed > 0 && <span className="du-conversation-tool-trouble">{words.tools.trouble(failed)}</span>}
    <span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span>
  </button>;
}

export interface ToolGroupProps extends Pick<ToolCardProps, "open" | "defaultOpen" | "size" | "onStopCall" | "onRetryCall" | "onOpenTarget" | "onOpenLink"> { work: WorkData; /** 外面已经有一行说过它做了什么，只列出每一次。 */ bare?: boolean;
  /** 收起时，改过的文件也各占一行，点开就地看改动。回复末尾已经列出文件时关掉。 */
  files?: boolean;
  /** 这一轮还在进行，而且后面还没有别的内容。 */
  going?: boolean;
  /** 展开或收起了。 */
  onFold?: (open: boolean) => void;
  /** 审阅一个文件的改动。 */
  onOpenChange?: ConversationHandlers["onOpenChange"] }

type Acts = Pick<ToolCardProps, "onStopCall" | "onRetryCall" | "onOpenTarget" | "onOpenLink">;

const most = 40, alike = 4;
const looking = new Set<ToolKind>(["read", "search", "web"]);

/** Looking at one thing after another is one act to the reader. Four in a row share a line; what failed or changed something never does, and none is put away while one of them is being read. */
function bundled(calls: ToolCallData[], left: (name: string) => boolean | undefined): (ToolCallData | ToolCallData[])[] {
  const out: (ToolCallData | ToolCallData[])[] = [];
  for (let from = 0; from < calls.length;) {
    let to = from;
    while (calls[to]?.kind === calls[from]!.kind && calls[to]!.state === "done" && looking.has(calls[to]!.kind)) to++;
    const read = left(`bundle/${calls[from]!.id}`) === undefined && calls.slice(from, to).some(({ id }) => left(`call/${id}`));
    if (to - from >= alike && !read) out.push(calls.slice(from, to)); else out.push(...calls.slice(from, to = Math.max(to, from + 1)));
    from = to;
  }
  return out;
}

const shortName = (target: string) => target.split(/[\\/]/).filter(Boolean).at(-1) ?? target;

function Bundle({ calls, size, ...acts }: Acts & { calls: ToolCallData[]; size: ConversationSize }) {
  const words = useWords(), id = useId(), [open, turn] = useFoldable(`bundle/${calls[0]!.id}`, ({ part }) => calls.some(({ id }) => ofCall(part, id))), names = [...new Set(calls.flatMap(({ target }) => target ? [shortName(target)] : []))];
  return <div className="du-conversation-tool" data-variant="line" data-bundle data-open={open || undefined}>
    <div className="du-conversation-tool-head"><button type="button" className="du-conversation-tool-line" aria-expanded={open} aria-controls={id} onClick={turn}>
      <span className="du-conversation-tool-icon"><Icon name={icons[calls[0]!.kind]} /></span><span className="du-conversation-tool-words"><span>{workSummary(calls, words)}</span>{!open && names.length > 0 && <span title={names.join("\n")}>{words.list(names)}</span>}</span>
      <span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span></button></div>
    <Fold open={open} id={id}><div className="du-conversation-work-lines">{calls.map(call => <ToolCard key={call.id} call={call} variant="line" size={size} {...acts} />)}</div></Fold>
  </div>;
}

const changing = new Set<ToolKind>(["edit", "create", "delete"]), touchedMost = 4;
interface Touched { path: string; calls: ToolCallData[]; added: number; removed: number }

/** The files a stretch of work changed, each once, in the order they were first touched, so a line never moves while the work goes on. */
function touchedIn(calls: readonly ToolCallData[]): Touched[] {
  const found = new Map<string, Touched>();
  for (const call of calls) {
    const path = call.target;
    if (!changing.has(call.kind) || call.state !== "done" || !path) continue;
    const { added, removed } = call.delta ?? { added: 0, removed: 0 }, file = found.get(path);
    if (file) { file.calls.push(call); file.added += added; file.removed += removed; } else found.set(path, { path, calls: [call], added, removed });
  }
  // Changed more than once, it counts by what is different in the end.
  return [...found.values()].map(file => { const net = file.calls.length > 1 && file.calls.every(({ files = 1 }) => files === 1) ? joinFiles(file.calls).changes.find(({ path }) => path === file.path) : undefined; return net ? { ...file, ...net } : file; });
}

const never = () => false, nameOfFile = (path: string) => `file/${path}`;

/** 改过的一个文件：点开就地看这几次改动，右边的按钮到旁边去审阅。 */
function FileLine({ file: { path, calls, added, removed }, size, onOpenTarget, onOpenChange, onOpenLink }: { file: Touched; size: ConversationSize } & Pick<ToolGroupProps, "onOpenTarget" | "onOpenChange" | "onOpenLink">) {
  const words = useWords(), reading = useReadingWords(), id = useId(), [open, turn] = useFoldable(nameOfFile(path), never), last = calls.at(-1)!, name = shortName(path), folder = path.slice(0, path.length - name.length).replace(/[\\/]$/, "");
  const shown = calls.flatMap(call => outputs(call).map((output, n) => ({ key: `${call.id}/${n}`, call, output }))), more = shown.length > 0, review = onOpenChange && (() => onOpenChange(path, last.id)), several = Math.max(...calls.map(({ files = 1 }) => files));
  const line = <><span className="du-conversation-tool-icon"><Icon name={icons[last.kind === "delete" ? "delete" : calls[0]!.kind]} /></span>
    <span className="du-conversation-tool-words" title={path}><span>{name}</span>{folder && <span>{folder}</span>}</span>{several > 1 && <span className="du-conversation-tool-got">{reading.among(several)}</span>}<ChangeCount added={added} removed={removed} /></>;
  return <li className="du-conversation-tool" data-variant="line" data-file data-open={open && more || undefined}>
    <div className="du-conversation-tool-head">{more ? <button type="button" className="du-conversation-tool-line" aria-expanded={open} aria-controls={id} onClick={turn}>{line}<span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span></button>
      : review ? <button type="button" className="du-conversation-tool-line" onClick={review}>{line}</button> : <div className="du-conversation-tool-line">{line}</div>}
      {more && review && <IconButton size="xs" icon="diff" label={words.list([reading.review, name])} hint={reading.review} onClick={review} />}</div>
    {more && <Fold open={open} id={id}><div className="du-conversation-tool-body">{shown.map(({ key, call, output }) => <ToolOutputView key={key} output={output} size={size} onOpenTarget={onOpenTarget && (target => onOpenTarget(target, call.id))} onOpenLink={onOpenLink} />)}</div></Fold>}
  </li>;
}

function FileLines({ files, size, ...acts }: { files: Touched[]; size: ConversationSize } & Pick<ToolGroupProps, "onOpenTarget" | "onOpenChange" | "onOpenLink">) {
  const words = useWords(), reading = useReadingWords(), [all, showAll] = useFoldable("files", never), shown = all || files.length <= touchedMost + 1 ? files : files.slice(0, touchedMost);
  return <ul className="du-conversation-work-files" aria-label={reading.changed}>{shown.map(file => <FileLine key={file.path} file={file} size={size} {...acts} />)}
    {shown.length < files.length && <li><button type="button" className="du-conversation-work-more" onClick={showAll}>{words.showMore(files.length - shown.length)}</button></li>}</ul>;
}

const lingering = 700;
/** What is under way, and for a moment what has just ended. A quick run of acts would otherwise blink between each of them and the count of them all. */
function useUnderWay(now: ToolCallData | undefined, going: boolean | undefined): ToolCallData | undefined {
  const [held, hold] = useState(now);
  if (now && now !== held) hold(now);
  useEffect(() => {
    if (now || !held) return;
    const timer = setTimeout(() => hold(undefined), going ? lingering : 0);
    return () => clearTimeout(timer);
  }, [now, held, going]);
  return now ?? (going ? held : undefined);
}

export function ToolGroup({ work: { calls }, bare, files, going, open: held, defaultOpen = false, onFold, onOpenChange, size, ...acts }: ToolGroupProps) {
  const words = useWords(), reading = useReadingWords(), scale = useSize(size), id = useId(), left = useLeft(), [open, turn] = useFoldable("work", ({ part }) => part.startsWith("call/"), held, defaultOpen, onFold);
  const running = useUnderWay(calls.findLast(({ state }) => state === "running" || state === "needs-you"), going);
  const [all, showAll] = useFoldable("all", ({ part }) => calls.slice(0, -most).some(({ id }) => ofCall(part, id)));
  // The arrows go from line to line; Tab still leads through everything inside an open one.
  const roving = useRoving({ selector: "button.du-conversation-tool-line:not([inert] *)", orientation: "vertical", loop: false });
  if (!calls.length) return null;
  // Opened while it was the only one, it is still being read when the next one begins, so the line that then stands for all of them is open as well.
  if (calls.length === 1) return <ToolCard call={calls[0]!} variant={bare ? "line" : "brief"} counted={files} size={scale} open={held} defaultOpen={defaultOpen} onOpenChange={next => { if (next !== open) turn(); }} {...acts} />;
  const shown = all ? calls : calls.slice(-most), lines = <div className="du-conversation-work-lines">
    {shown.length < calls.length && <button type="button" className="du-conversation-work-more" onClick={showAll}>{words.showMore(calls.length - shown.length)}</button>}
    {bundled(shown, left).map(one => Array.isArray(one) ? <Bundle key={`bundle/${one[0]!.id}`} calls={one} size={scale} {...acts} /> : <ToolCard key={one.id} call={one} variant="line" size={scale} {...acts} />)}
  </div>;
  if (bare) return <div className="du-conversation du-conversation-work" data-size={scale} data-bare onKeyDown={roving}>{lines}</div>;
  // One whose effect nobody knows stays in sight as well, whatever was done after it.
  const { standing } = troubleIn(calls), wrong = calls.filter(call => standing.includes(call) || call.state === "stopped" && !!call.error), done = workSummary(calls, words);
  // A change that is open for reading stays where it is when the reply takes over the list of its files.
  const touched = touchedIn(calls).filter(({ path }) => files || left(nameOfFile(path)));
  return <div className="du-conversation du-conversation-work" data-size={scale} data-live={running ? true : undefined} data-open={open || undefined} onKeyDown={roving}>
    <WorkLine said={done || (running ? words.tools.working : reading.steps(calls.length))} failed={standing.length} open={open} controls={id} onTurn={turn}>{running && !open && <>
      {running.state === "needs-you" && <StateMark state="needs-you" size="md" />}
      <span className="du-conversation-tool-words" key={running.id}><span className="du-conversation-shimmer">{actWords(running, words)}</span><Target call={running} /></span>
      <span className="du-conversation-tool-got">{done || reading.step(calls.length)}</span><Elapsed from={calls[0]!.startedAt} live />
    </>}</WorkLine>
    {/* What went wrong and still stands is not hidden by a fold. */}
    {!open && wrong.length > 0 && <div className="du-conversation-work-lines">{wrong.slice(-3).map(call => <ToolCard key={call.id} call={call} variant="line" size={scale} {...acts} />)}</div>}
    {!open && touched.length > 0 && <FileLines files={touched} size={scale} onOpenChange={onOpenChange} onOpenTarget={acts.onOpenTarget} onOpenLink={acts.onOpenLink} />}
    <Fold open={open} id={id}>{lines}</Fold>
  </div>;
}
