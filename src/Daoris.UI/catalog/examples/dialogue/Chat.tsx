/* 对话这一侧：标题、消息、等你决定的事、输入栏。做了什么都用 onChange 交出去。 */
import { useEffect, useMemo, useRef } from "react";
import { ArtifactCard } from "../../../src/artifacts/index.ts";
import {
  ActivityBar, Conversation, ConversationEmpty, ConversationFlow, ConversationHeader, useReadingPlace, type ConversationEntry, type ConversationFlowHandle,
} from "../../../src/conversation/index.ts";
import { Button, Callout, newId } from "../../../src/foundation/index.ts";
import { useWorkspace } from "../../../src/navigation/index.ts";
import {
  AttachmentTray, Composer, ComposerBar, ComposerBox, ComposerEditor, ComposerFoot, ComposerShelf, PromptQueue, QuoteStrip, RunPicker, SendControl, ToolMenu,
  asAttachment, useComposer, type PromptAttachment, type PromptEditorHandle,
} from "../../../src/prompt/index.ts";
import { efforts, helper, material, models } from "./samples.ts";
import { answer, enqueue, pause, resume, send, type Talk } from "./script.ts";

export type Change = (how: (talk: Talk) => Talk) => void;
export const runState = { idle: "idle", running: "running", asking: "needs-you", paused: "stopped" } as const;

const starters = [
  { id: "write", title: "写一页旧书交换的邀请", detail: "带上示例材料，发给同楼的邻居" },
  { id: "plain", title: "先不带材料，写个初稿", detail: "用示例自带的时间和场地" },
];

function AddMenu({ onSample }: { onSample: () => void }) {
  const { pickFiles } = useComposer();
  return <ToolMenu entries={[
    { id: "sample", label: "附上示例材料", detail: material.name, icon: "fileText", onSelect: onSample },
    { id: "files", label: "选择本机文件", detail: "只用到文件名，不读取内容", icon: "attach", onSelect: () => pickFiles?.() },
  ]} />;
}

/** 切回当前对话时恢复输入焦点，从成稿定位时则回到对应的那条消息。 */
export function Chat({ talk, focus, onChange }: { talk: Talk; focus?: { entry?: string }; onChange: Change }) {
  const space = useWorkspace()!, side = space.inspector;
  const flow = useRef<ConversationFlowHandle>(null), editor = useRef<PromptEditorHandle>(null);
  useReadingPlace(flow, talk.id);
  const { paper, state } = talk, versions = paper?.artifact.versions ?? [], working = state === "running" || state === "asking";
  const asking = talk.entries.findLast(entry => entry.kind === "permission")?.id;

  useEffect(() => {
    if (!focus) return;
    // 等抽屉把焦点还完，再放到输入栏。
    const frame = requestAnimationFrame(() => {
      if (focus.entry && flow.current?.toEntry(focus.entry, { focus: true })) return;
      editor.current?.focus("end");
    });
    return () => cancelAnimationFrame(frame);
  }, [focus]);

  // 自己的内容换成 custom 条目，其余原样交给对话流。
  const entries = useMemo(() => talk.entries.map((entry): ConversationEntry => {
    if (entry.kind !== "paper") return entry;
    const version = versions[entry.version - 1];
    return {
      id: entry.id, at: entry.at, kind: "custom", from: helper,
      render: () => paper && <ArtifactCard title={paper.artifact.title} kind="document" format="Markdown" status={version ? "ready" : paper.artifact.status} progress={paper.progress}
        version={entry.version} outdated={entry.version < versions.length} active={side.open && (talk.view ?? versions.at(-1)?.id) === version?.id}
        onOpen={() => { onChange(now => ({ ...now, view: version?.id })); side.setOpen(true); }}
        onStop={() => onChange(pause)} onResume={state === "paused" ? () => onChange(resume) : undefined} />,
    };
  }), [talk.entries, talk.view, paper, state, side.open]);

  const attach = (...added: PromptAttachment[]) => onChange(now => ({ ...now, attachments: [...now.attachments.filter(old => !added.some(({ id }) => id === old.id)), ...added] }));
  const start = (id: string) => onChange(now => ({ ...now, draft: [starters.find(one => one.id === id)!.title], attachments: id === "write" ? [material] : [] }));

  return (
    <Conversation
      header={
        <ConversationHeader title={talk.title} detail={talk.brief ? "只用来试草稿和切换" : "模拟回复，不联网"} state={runState[state]} onRename={title => onChange(now => ({ ...now, title }))}
          onBack={space.sidebar.open ? undefined : () => space.sidebar.setOpen(true)}>
          {paper && <Button size="sm" variant="ghost" icon="panelRight" aria-pressed={side.open} onClick={side.toggle}>成稿</Button>}
        </ConversationHeader>
      }
      dock={<>
        {state === "asking" && <ActivityBar activity={{ id: talk.id, who: helper, state: "needs-you", now: "等你决定能不能读取文件" }} onAnswer={() => { if (asking) flow.current?.toEntry(asking, { focus: true }); }} />}
        {state === "paused" && (
          <Callout live icon="circlePause" title="已暂停" actions={<Button size="sm" variant="solid" icon="play" onClick={() => onChange(resume)}>继续</Button>}>写到一半的内容都在。也可以直接说新的要求，从那里重新开始。</Callout>
        )}
        <PromptQueue items={talk.queue.map(({ id, text }) => ({ id, text, state: "waiting" }))}
          onRemove={id => onChange(now => ({ ...now, queue: now.queue.filter(one => one.id !== id) }))}
          onEdit={id => onChange(now => ({ ...now, draft: [...now.draft, now.queue.find(one => one.id === id)?.text ?? ""], queue: now.queue.filter(one => one.id !== id) }))} />
        <Composer key={talk.id} editorRef={editor} draft={talk.draft} onDraftChange={draft => onChange(now => ({ ...now, draft }))} attachments={talk.attachments} quotes={talk.quotes}
          activity={working ? "running" : "idle"} alternate="interrupt" blocked={talk.dirty ? "源文里有没保存的修改，先保存或放弃" : undefined}
          onStop={() => onChange(pause)} onFiles={files => attach(...files.map(({ name, size }) => ({ id: newId("file"), name, size, caution: "示例不读取内容" })))}
          onSubmit={({ text, attachments, quotes, how }) => onChange(now => (how === "queue" ? enqueue : send)({ ...now, attachments: [], quotes: [] }, {
            text: text || "看看附上的内容", attachments: attachments.map(asAttachment), quote: quotes[0],
          }))}>
          <ComposerBox>
            {talk.attachments.length + talk.quotes.length > 0 && <ComposerShelf>
              <QuoteStrip quotes={talk.quotes} onRemove={() => onChange(now => ({ ...now, quotes: [] }))} />
              <AttachmentTray items={talk.attachments} onRemove={id => onChange(now => ({ ...now, attachments: now.attachments.filter(file => file.id !== id) }))} />
            </ComposerShelf>}
            <ComposerEditor placeholder="说说想写什么" ghost={!working && talk.draft.length === 0 && versions.length === 1 ? "加上下雨时的安排" : undefined} />
            <ComposerBar start={<AddMenu onSample={() => attach(material)} />} end={<>
              <RunPicker models={models} efforts={efforts} value={talk.choice} onChange={choice => onChange(now => ({ ...now, choice }))} />
              <SendControl ways={["queue", "interrupt"]} />
            </>} />
          </ComposerBox>
          <ComposerFoot />
        </Composer>
      </>}>
      <ConversationFlow key={talk.id} ref={flow} entries={entries} onPermission={(id, given) => onChange(now => answer(now, id, given))}
        onQuote={quote => { onChange(now => ({ ...now, quotes: [{ ...quote, id: newId("quote") }] })); editor.current?.focus("end"); }}
        empty={<ConversationEmpty title="想写点什么？" detail="选一个开头，或直接在下面输入。回复是写好的，用来试完整过程。" suggestions={starters} onSuggest={id => { start(id); editor.current?.focus("end"); }} />} />
    </Conversation>
  );
}
