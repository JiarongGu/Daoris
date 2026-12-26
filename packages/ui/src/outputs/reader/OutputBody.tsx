// 一项产出此刻该给人看什么：内容、等待、空、没取到、没成、取不到了。阅读区和对话里的摘录共用。
import type { ReactNode } from "react";
import { Button } from "../../foundation/Button.tsx";
import { Empty, ErrorState } from "../../foundation/Empty.tsx";
import { useDelayed } from "../../foundation/hooks.ts";
import { SkeletonText } from "../../foundation/Loading.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { Duration, Timestamp } from "../../foundation/Time.tsx";
import { useTerminalBuffer } from "../../developer/terminal/TerminalView.tsx";
import type { OutputReading } from "../core/content.ts";
import { isBlank } from "../core/facts.ts";
import { isLive } from "../core/gather.ts";
import type { OutputActing } from "../parts/Acts.tsx";
import type { OutputItem } from "../types.ts";
import { useWords } from "../words.ts";
import { OutputContentView, type OutputContentViewProps } from "./OutputContentView.tsx";
import "../styles/parts.css";
import "../styles/reader.css";

interface BodyProps extends Omit<OutputContentViewProps, "content"> { item: OutputItem; reading: OutputReading; acting: OutputActing }

function Waiting({ item, compact }: { item: OutputItem; compact: boolean }) {
  const words = useWords();
  return (
    <Empty layout={compact ? "line" : "panel"} title={item.state === "waiting" ? words.waitsTitle : words.waitingOutput} description={item.now ?? (compact ? undefined : words.waitingHint)}
      art={<span className="du-outputs-waiting"><Spinner size="xl" />{item.startedAt !== undefined && <Duration since={item.startedAt} />}</span>} />
  );
}

function Fetching({ compact }: { compact: boolean }) {
  const words = useWords();
  const shown = useDelayed(true);
  return <div role="status" className="du-outputs-fetching">{shown && <><span className="du-foundation-hidden">{words.loading}</span><SkeletonText lines={compact ? 3 : 7} /></>}</div>;
}

export function OutputBody({ item, reading, acting, variant = "reader", ...view }: BodyProps): ReactNode {
  const words = useWords();
  const content = reading.piece?.content;
  // 缓冲从空变成有，要跟着换。
  useTerminalBuffer(content?.type === "terminal" ? content.buffer : undefined);
  const compact = variant === "excerpt", size = compact ? "line" as const : "panel" as const;
  const { can, run, act } = acting;
  const again = (label: string) => can.retry ? <Button size="sm" icon="refresh" busy={act.busy === "retry"} onClick={() => void run.retry()}>{label}</Button> : undefined;
  if (item.state === "gone") return <Empty layout={size} art="broken" title={words.goneTitle} description={item.error ?? words.goneHint} actions={again(words.redo)} />;
  if (item.state === "queued") return <Empty layout={size} art="inbox" title={words.queuedTitle} description={words.queuedHint} />;
  if (content && !isBlank(content)) return <OutputContentView item={item} content={content} variant={variant} {...view} />;
  if (reading.loading) return <Fetching compact={compact} />;
  if (reading.error && !content) return <ErrorState layout={size} title={words.loadFailed} description={reading.error} onRetry={reading.retry} />;
  if (isLive(item)) return <Waiting item={item} compact={compact} />;
  if (item.state === "failed") return <Empty layout={size} role="alert" art="broken" title={words.failedTitle} description={[item.error, item.exitCode !== undefined && words.exit(item.exitCode)].filter(Boolean).join(" · ")} actions={again(words.retry)} />;
  if (item.state === "stopped") return <Empty layout={size} art="inbox" title={words.stoppedTitle} description={item.error} actions={again(words.retry)} />;
  // 有内容、只是空的，和根本没有内容可看，是两回事。
  if (content || item.kind === "command" || item.kind === "task" || item.kind === "tool") {
    return (
      <Empty layout={size} art="done" title={words.noOutput}
        description={<>{item.exitCode !== undefined && `${words.exit(item.exitCode)} · `}{item.endedAt !== undefined && item.startedAt !== undefined && <><Duration since={item.startedAt} until={item.endedAt} /> · </>}{item.endedAt !== undefined ? <Timestamp at={item.endedAt} /> : words.noOutputHint}</>} />
    );
  }
  return <Empty layout={size} art="folder" title={words.noContent} description={words.noContentHint} />;
}
