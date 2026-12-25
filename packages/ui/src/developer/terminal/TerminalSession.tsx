/** 一段终端会话：命令一条条排下来，底下是输入行，有历史、有补全、能打断。 */
import { useEffect, useImperativeHandle, useMemo, useRef, useState, type CSSProperties, type ReactNode, type Ref } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { Button, IconButton } from "../../foundation/button.tsx";
import { cx } from "../../foundation/utils.ts";
import type { FilePlace } from "../core/paths.ts";
import type { DeveloperSize } from "../core/text.ts";
import { useFollow } from "../hooks/follow.ts";
import { useWords } from "../words.ts";
import { CommandCard, type CommandRun } from "./CommandCard.tsx";
import { CommandInput, useRecall, type CommandInputHandle } from "./CommandInput.tsx";
import "../styles/base.css";
import { Empty } from "../../foundation/empty.tsx";
import "../styles/terminal.css";

export interface TerminalSessionProps {
  runs: readonly CommandRun[];
  /** 当前目录，写在输入行上方。 */
  cwd?: string;
  title?: ReactNode;
  size?: DeveloperSize;
  /** 给了才有输入行。命令在跑时再提交，由外面决定排队还是拒绝。 */
  onRun?: (command: string) => unknown;
  /** Ctrl+C 或「停止」。 */
  onStop?: (run: CommandRun) => void | Promise<unknown>;
  onRerun?: (run: CommandRun) => void | Promise<unknown>;
  onClear?: () => void;
  onOpenFile?: (place: FilePlace) => void;
  onOpenUrl?: (url: string) => void;
  onExpand?: (run: CommandRun) => void;
  /** 上下键翻的历史，旧的在前；不给就用 `runs` 里的。 */
  history?: readonly string[];
  /** 按已敲的字给出整条补全；不给就从历史里找。 */
  complete?: (text: string) => string | undefined;
  /** 不能输入的原因，例如「只读会话」。 */
  disabledReason?: string;
  placeholder?: string;
  extras?: ReactNode;
  label?: string;
  className?: string;
  style?: CSSProperties;
  ref?: Ref<CommandInputHandle>;
}

export function TerminalSession({
  runs, cwd, title, size = "small", onRun, onStop, onRerun, onClear, onOpenFile, onOpenUrl, onExpand, history: given, complete, disabledReason,
  placeholder, extras, label, className, style, ref,
}: TerminalSessionProps) {
  const words = useWords();
  const [view, setView] = useState<HTMLDivElement | null>(null);
  const [list, setList] = useState<HTMLDivElement | null>(null);
  const input = useRef<CommandInputHandle>(null);
  const [text, setText] = useState("");
  const [tall, setTall] = useState(0);
  const running = runs.findLast((run) => run.state === "running");
  const { follow, setFollow } = useFollow(view, `${runs.length}:${tall}`);

  // 卡片展开、输出变长都会改变总高，靠它知道该不该跟到底。
  useEffect(() => {
    if (!list) return;
    const observer = new ResizeObserver(() => setTall(list.offsetHeight));
    observer.observe(list);
    return () => observer.disconnect();
  }, [list]);

  const history = useMemo(() => {
    const all = given ?? runs.map((run) => run.command);
    // 连着重复的只算一条。
    return all.filter((command, index) => command.trim() && command !== all[index - 1]);
  }, [given, runs]);
  const { recall, rest, walking } = useRecall(history, text);
  const completion = () => {
    if (!text || text.includes("\n") || walking()) return "";
    const full = complete ? complete(text) : history.findLast((command) => command.startsWith(text) && command !== text && !command.includes("\n"));
    return full?.startsWith(text) ? full.slice(text.length) : "";
  };
  const submit = () => {
    const command = text.trim();
    if (!command || !onRun || disabledReason) return;
    onRun(command);
    setText("");
    rest();
    setFollow(true);
  };
  useImperativeHandle(ref, () => ({ focus: () => input.current?.focus(), insert: (piece) => input.current?.insert(piece) }), []);

  return (
    <section className={cx("du-developer-frame", "du-developer-session", className)} data-size={size} style={style} aria-label={label ?? words.terminal}>
      <header className="du-developer-toolbar">
        <div className="du-developer-title">
          <Icon name="terminal" size="md" />
          {title && <strong className="du-developer-term-title">{title}</strong>}
          <span className="du-developer-meta" role="status">{running ? words.runningNow : words.commandCount(runs.length)}</span>
        </div>
        <div className="du-developer-tools">
          {extras}
          {onClear && <IconButton size="sm" icon="trash" label={words.clearOutput} shortcut="ctrl+l" disabled={!runs.length} onClick={onClear} />}
          {running && onStop && <Button size="sm" tone="danger" icon="stop" action={() => onStop(running)}>{words.stop}</Button>}
        </div>
      </header>
      <div className="du-developer-body">
        <div ref={setView} className="du-developer-scroller" tabIndex={0} role="log" aria-live="off" aria-label={words.output}>
          {runs.length ? (
            <div ref={setList} className="du-developer-session-list">
              {runs.map((run) => (
                <CommandCard key={run.id} run={run} size={size} defaultOpen onStop={onStop} onRerun={onRerun} onOpenFile={onOpenFile} onOpenUrl={onOpenUrl} onExpand={onExpand} />
              ))}
            </div>
          ) : <Empty icon="terminal" title={words.noCommands} description={onRun ? words.noCommandsHint : undefined} />}
        </div>
        {!follow && runs.length > 0 && <button type="button" className="du-developer-to-end" onClick={() => setFollow(true)}><Icon name="arrowDown" size="sm" />{words.toEnd}</button>}
      </div>
      {onRun && (
        <CommandInput
          ref={input} value={text} onChange={setText} onSubmit={submit} hint={completion()} onRecall={recall} onStop={running && onStop && (() => void onStop(running))} onClear={onClear}
          readOnly={!!disabledReason} placeholder={disabledReason ?? placeholder} above={cwd}
        >
          <IconButton size="xs" icon="play" label={words.runCommand} shortcut="enter" disabled={!text.trim() || !!disabledReason} onClick={submit} />
        </CommandInput>
      )}
    </section>
  );
}
