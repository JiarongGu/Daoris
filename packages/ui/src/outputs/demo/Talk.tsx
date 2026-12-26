// 对话和产出摆在一起。从对话点过去，从产出跳回来，两边都走公开的接口。
import { useEffect, useMemo, useRef, useState, type KeyboardEvent, type RefObject } from "react";
import { ActivityBar, Conversation, ConversationFlow, ConversationHeader, QuotedPassage, type ActivityData, type ConversationEntry, type ConversationFlowHandle, type Quote } from "../../conversation/index.ts";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { isComposing } from "../../foundation/utils.ts";
import { OutputButton, outputOfCall, OutputTasks, useOutputs, withReplyOutputs } from "../index.ts";

/** 示例自用的输入框。正式的在 prompt 目录里。 */
function Composer({ quote, onDrop, onSend, busy, hint }: { quote: Quote | undefined; onDrop: () => void; onSend: (text: string) => void; busy: boolean; hint: string }) {
  const [text, setText] = useState(""), field = useRef<HTMLTextAreaElement>(null);
  useEffect(() => { if (quote) field.current?.focus(); }, [quote]);
  const send = () => { if (text.trim() && !busy) { onSend(text.trim()); setText(""); } };
  const pressed = (event: KeyboardEvent) => { if (event.key === "Enter" && !event.shiftKey && !isComposing(event)) { event.preventDefault(); send(); } };
  return (
    <div className="du-outputs-demo-composer">
      {quote && <div><QuotedPassage quote={quote} /><IconButton size="xs" icon="close" label="不带这一份" onClick={onDrop} /></div>}
      <textarea ref={field} rows={1} value={text} aria-label="接着说" placeholder={hint} onChange={(event) => setText(event.target.value)} onKeyDown={pressed} />
      <Button size="sm" variant="solid" disabled={!text.trim()} disabledReason={busy && text.trim() ? "这一轮结束后再发" : undefined} onClick={send}>发送</Button>
    </div>
  );
}

export interface TalkProps {
  title: string;
  description: string;
  hint: string;
  entries: readonly ConversationEntry[];
  activity: ActivityData | undefined;
  flow: RefObject<ConversationFlowHandle | null>;
  quote: Quote | undefined;
  onQuote: (quote: Quote | undefined) => void;
  onSend: (text: string) => void;
  onStop: () => void;
  onSay: (words: string) => void;
}

export function Talk({ title, description, hint, entries, activity, flow, quote, onQuote, onSend, onStop, onSay }: TalkProps) {
  const { items, open } = useOutputs();
  const shown = useMemo(() => withReplyOutputs(entries, { items }), [entries, items]);
  return (
    <Conversation
      header={<ConversationHeader title={title} description={description} {...(activity ? { state: "running" as const } : {})}><OutputButton /></ConversationHeader>}
      dock={<><OutputTasks />{activity && <ActivityBar activity={activity} onStop={onStop} />}<Composer quote={quote} busy={!!activity} hint={hint} onDrop={() => onQuote(undefined)} onSend={(text) => { onSend(text); onQuote(undefined); }} /></>}
    >
      <ConversationFlow ref={flow} entries={shown} onQuote={onQuote} onOpenLink={(href) => onSay(`链接指向 ${href}`)}
        onOpenTarget={(target, call) => { const item = outputOfCall(items, call); if (item) open(item.id, target); else onSay(`打开 ${target}`); }} />
    </Conversation>
  );
}
