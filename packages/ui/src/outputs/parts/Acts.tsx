// 对一项产出能做的事。哪些按钮出现，看宿主给了哪些回调、这一项此刻是什么处境。
import { useActing } from "../../foundation/act.ts";
import { IconButton } from "../../foundation/Button.tsx";
import { InlineMessage } from "../../foundation/Feedback.tsx";
import { writeClipboard } from "../../foundation/utils.ts";
import { Menu, type MenuEntryList } from "../../navigation/overlay/Menu";
import { isLive, isSettled } from "../core/gather.ts";
import { useOutputParts, useOutputs } from "../OutputsProvider.tsx";
import type { OutputItem } from "../types.ts";
import { useWords } from "../words.ts";
import "../styles/parts.css";

/** 这一项的动作和它们的进展。失败的原因由放按钮的地方显示。 */
export function useOutputActs(item: OutputItem) {
  const words = useWords();
  const { handlers } = useOutputParts();
  const { reveal } = useOutputs();
  const act = useActing(words.failed);
  const { onReveal, onSave, onStop, onRetry, onQuote, onOpenPlace, menu } = handlers;
  const ready = item.state === "done" || item.state === "stopped";
  const can = {
    reveal: !!onReveal, save: !!onSave && ready, stop: !!onStop && isLive(item) && item.stoppable !== false, retry: !!onRetry && isSettled(item) && item.state !== "done", quote: !!onQuote && isSettled(item) && item.state !== "gone",
    place: !!onOpenPlace && !!item.place && item.state !== "gone",
  };
  const run = {
    reveal: () => act.run("reveal", async () => { if (!await reveal(item)) throw new Error(words.notLoaded); }),
    save: () => act.run("save", () => onSave?.(item)), stop: () => act.run("stop", () => onStop?.(item)), retry: () => act.run("retry", () => onRetry?.(item)),
    quote: () => act.run("quote", () => onQuote?.(item)), place: () => act.run("place", () => onOpenPlace?.(item)),
  };
  const copy = (text: string) => act.run("copy", async () => { if (!await writeClipboard(text)) throw new Error(words.failed); });
  const entries: MenuEntryList = [
    can.quote && { id: "quote", label: words.quote, icon: "quote", onSelect: () => void run.quote() },
    can.place && { id: "place", label: words.openPlace, icon: "folderOpen", onSelect: () => void run.place() },
    !!item.place && { id: "copy-place", label: words.copyPlace, icon: "copy", onSelect: () => void copy(item.place!) },
    !!item.command && { id: "copy-command", label: words.copyCommand, icon: "terminal", onSelect: () => void copy(item.command!) },
    can.retry && { id: "retry", label: item.state === "gone" ? words.redo : words.retry, icon: "refresh", onSelect: () => void run.retry() },
    { type: "separator" }, ...menu?.(item) ?? [],
  ];
  return { act, can, run, entries };
}

export type OutputActing = ReturnType<typeof useOutputActs>;

export interface OutputActsProps {
  /** `useOutputActs(item)` 取来的动作。忙和失败只有一份，由放按钮的地方显示。 */
  acting: OutputActing;
  size?: "xs" | "sm";
  /** 旁边已经有回到对话的入口时关掉。 */
  reveal?: boolean;
  /** 这一行只说这一项里的一个文件时关掉，不拿整项的动作冒充它的。 */
  whole?: boolean;
  /** 地方小，取回也收进“更多”。 */
  few?: boolean;
  /** 接在“更多”后面的。 */
  more?: MenuEntryList;
}

export function OutputActs({ acting: { act, can, run, entries: own }, size = "sm", reveal = true, whole = true, few = false, more = [] }: OutputActsProps) {
  const words = useWords();
  const entries: MenuEntryList = [
    whole && few && can.save && { id: "save", label: words.save, icon: "download", onSelect: () => void run.save() }, ...whole ? own : [], { type: "separator" }, ...more,
  ];
  return (
    <span className="du-outputs-acts">
      {whole && can.stop && <IconButton size={size} icon="stop" label={words.stop} busy={act.busy === "stop"} onClick={() => void run.stop()} />}
      {reveal && can.reveal && <IconButton size={size} icon="chat" label={words.reveal} busy={act.busy === "reveal"} onClick={() => void run.reveal()} />}
      {whole && !few && can.save && <IconButton size={size} icon="download" label={words.save} busy={act.busy === "save"} onClick={() => void run.save()} />}
      {entries.some((entry) => entry && entry.type !== "separator") && <Menu label={words.more} align="end" entries={entries} trigger={<IconButton size={size} icon="more" label={words.more} />} />}
    </span>
  );
}

export const ActProblem = ({ acting }: { acting: OutputActing }) => acting.act.error ? <InlineMessage tone="danger" className="du-outputs-problem">{acting.act.error}</InlineMessage> : null;
