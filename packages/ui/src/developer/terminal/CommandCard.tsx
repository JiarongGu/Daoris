/** 跑过的一条命令：命令、在哪里跑、结果如何、用了多久，以及输出的末尾。 */
import type { ReactNode } from "react";
import { Icon, type IconName } from "../../foundation/icon.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { Button, IconButton, CopyButton } from "../../foundation/button.tsx";
import { Duration } from "../../foundation/time.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { CodeText } from "../code/CodeBlock.tsx";
import type { FilePlace } from "../core/paths.ts";
import { TerminalBuffer } from "../core/terminal.ts";
import type { DeveloperSize } from "../core/text.ts";
import { useControlled } from "../hooks/basics.ts";
import { useWords } from "../words.ts";
import { TerminalView, useTerminalBuffer, useTerminalReading } from "./TerminalView.tsx";
import "../styles/base.css";
import "../styles/terminal.css";

export type CommandState = "queued" | "running" | "done" | "failed" | "stopped" | "timeout" | "refused";

export interface CommandRun {
  id: string;
  command: string;
  /** 一句人话，说这条命令是为了什么。 */
  purpose?: string;
  cwd?: string;
  state: CommandState;
  startedAt?: number;
  endedAt?: number;
  exitCode?: number;
  /** 一整段文字，或正在写入的缓冲。 */
  output?: string | TerminalBuffer;
}

export interface CommandCardProps extends RootProps<HTMLElement> {
  run: CommandRun;
  size?: DeveloperSize;
  /** 展开时最多显示几行，再长就滚，默认 14。 */
  fit?: number;
  open?: boolean;
  /** 默认：正在跑的与没成的展开，成了的收起。 */
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean) => void;
  onStop?: (run: CommandRun) => void | Promise<unknown>;
  onRerun?: (run: CommandRun) => void | Promise<unknown>;
  onOpenFile?: (place: FilePlace) => void;
  onOpenLink?: (url: string) => void;
  /** 给了就能把输出放到大面板里看。 */
  onExpand?: (run: CommandRun) => void;
  actions?: ReactNode;
}

const ICONS: Partial<Record<CommandState, IconName>> = { queued: "clock", done: "success", failed: "failure", stopped: "stop", timeout: "clock", refused: "ban" };

export function CommandCard({
  run, size = "sm", fit = 14, open: held, defaultOpen, onOpenChange, onStop, onRerun, onOpenFile, onOpenLink, onExpand, actions, className, style, ref,
}: CommandCardProps) {
  const words = useWords();
  const { state, command, output } = run;
  const [open, setOpen] = useControlled(held, defaultOpen ?? (state === "running" || state === "failed" || state === "timeout"), onOpenChange);
  const reading = useTerminalReading(output instanceof TerminalBuffer ? { buffer: output } : { text: output?.trimEnd() ?? "" });
  const { buffer } = reading;
  useTerminalBuffer(buffer);
  const { last } = buffer;
  const going = state === "running";
  const lines = command.split("\n").length;
  return (
    <article style={style} ref={ref} className={cx("du-developer-command", className)} data-state={state} data-open={open || undefined} aria-label={words.commandOf(command)}>
      <header>
        <button type="button" className="du-developer-command-head" aria-expanded={open} onClick={() => setOpen(!open)}>
          <span className="du-developer-command-state">{going ? <Spinner size="md" /> : <Icon name={ICONS[state] ?? "terminal"} size="md" />}</span>
          <span className="du-developer-command-text">
            {run.purpose && <strong>{run.purpose}</strong>}
            <CodeText value={open || lines === 1 ? command.split("\n")[0] : `${command.split("\n")[0]} …`} language="shell" />
          </span>
          <span className="du-developer-command-facts">
            <span role="status">{words.commandStates[state]}{state === "failed" && run.exitCode !== undefined && ` ${words.exitCode(run.exitCode)}`}</span>
            {run.startedAt !== undefined && (going || run.endedAt !== undefined) && <Duration since={run.startedAt} until={going ? undefined : run.endedAt} />}
            <Icon name={open ? "chevronUp" : "chevronDown"} size="sm" />
          </span>
        </button>
        <span className="du-developer-tools">
          {actions}
          {going && onStop && <Button size="xs" tone="danger" icon="stop" action={() => onStop(run)}>{words.stop}</Button>}
          {!going && state !== "queued" && onRerun && <IconButton size="xs" icon="refresh" label={words.rerun} action={() => onRerun(run)} />}
          <CopyButton value={command} size="xs" label={words.copyCommand} />
        </span>
      </header>
      {!open && going && last && <p className="du-developer-command-last" aria-hidden="true">{last}</p>}
      {open && (
        <div className="du-developer-command-body">
          {lines > 1 && <pre className="du-developer-command-script" tabIndex={0}>{command.split("\n").map((line, index) => <CodeText key={index} value={line} language="shell" />)}</pre>}
          {run.cwd && <p className="du-developer-command-cwd"><Icon name="folder" size="xs" />{run.cwd}</p>}
          {!buffer.empty ? (
            <TerminalView
              reading={reading} toolbar="over" variant="bare" size={size} fit={fit} state={going ? "running" : "idle"} onOpenFile={onOpenFile} onOpenLink={onOpenLink}
              label={words.outputOf(command)}
            />
          ) : <p className="du-developer-command-none">{going ? words.waitingOutput : state === "queued" ? words.commandStates.queued : words.noOutput}</p>}
          {!buffer.empty && onExpand && (
            <footer>
              <span>{words.lineCount(buffer.end)}</span>
              <span className="du-developer-tools"><Button size="xs" variant="ghost" icon="expand" onClick={() => onExpand(run)}>{words.fullOutput}</Button></span>
            </footer>
          )}
        </div>
      )}
    </article>
  );
}
