/* 眼前的这一段：标题、对话、输入栏。草稿和看到哪里各归各的，切走再回来都还在。搜到的在更早的内容里，就先载入再停过去。 */
import { useEffect, useMemo, useRef, type ReactNode } from "react";
import {
  ActivityBar, Conversation, ConversationDetailsButton, ConversationEmpty, ConversationFind, ConversationFlow, ConversationHeader, MinimizedPanels, seekEntries, useConversationFind, useReadingPlace,
  type ConversationCorner, type ConversationFlowHandle, type ConversationMenuEntry, type ConversationPlace, type PermissionAnswer, type QuestionAnswer,
} from "../../../src/conversation/index.ts";
import { Button, Callout, IconButton } from "../../../src/foundation/index.ts";
import { useWorkspace } from "../../../src/navigation/index.ts";
import { PromptComposer, type PromptDraft, type PromptEditorHandle } from "../../../src/prompt/index.ts";
import type { Talk } from "./data.ts";
import { panelOf } from "./Panels.tsx";
import { asked } from "./story.ts";

/** 打开一段对话之后停在哪里。`entry` 是要看的那一条，`place` 是其中的哪几个字。都没有就把光标放进输入栏。 */
export interface Landing { talk: string; entry?: string; place?: ConversationPlace }

export interface ChatProps {
  talk: Talk;
  landing?: Landing;
  draft: PromptDraft;
  corner: ConversationCorner;
  menu: ConversationMenuEntry[];
  children?: ReactNode;
  onDraft: (draft: PromptDraft) => void;
  onSend: (text: string) => void;
  onStop: () => void;
  onRename: (title: string) => void;
  onAnswer: (question: string, answer: QuestionAnswer) => void;
  onPermission: (permission: string, answer: PermissionAnswer) => void;
  onUnarchive: () => void;
  onCorner: (corner: ConversationCorner) => void;
  onRestore: (panel: string) => void;
  onMinimize: () => void;
  onClosePanel: (panel: string) => void;
  /** 取更早的内容。取到了才算完。 */
  onPast: () => Promise<void>;
  /** 在右边打开一份附件，给了位置就停在那几个字上。 */
  onPaper: (place: ConversationPlace) => void;
  /** 到列表里，在所有对话中找。 */
  onWiden: (query: string) => void;
}

export function Chat({ talk, landing, draft, corner, menu, onDraft, onSend, onStop, onRename, onAnswer, onPermission, onUnarchive, onCorner, onRestore, onMinimize, onClosePanel, onPast, onPaper, onWiden }: ChatProps) {
  const { sidebar, inspector } = useWorkspace()!, flow = useRef<ConversationFlowHandle>(null), editor = useRef<PromptEditorHandle>(null);
  const goal = landing?.talk === talk.id ? landing.entry : undefined, waits = talk.state === "needs-you" ? asked(talk) : undefined, open = inspector.open && !talk.big;
  useReadingPlace(flow, talk.id, { skip: !!goal || !!talk.unreadFrom });

  const finding = useConversationFind(flow), wanted = finding.open ? finding.bar.query?.trim() ?? "" : "", { past } = talk;
  const beyond = useMemo(() => wanted && past ? seekEntries([{ id: talk.id, entries: past }], wanted) : undefined, [wanted, past, talk.id]);

  const arrived = useRef<Landing>(undefined);
  useEffect(() => {
    if (landing?.talk !== talk.id || arrived.current === landing) return;
    // 要看的那一条还没载入：取来以后，这里会再走一遍。
    if (landing.entry && past?.some(({ id }) => id === landing.entry)) { void onPast(); return; }
    // 等抽屉把焦点还完再接手。触屏上不抢，免得键盘弹出来。
    const frame = requestAnimationFrame(() => {
      arrived.current = landing;
      if (landing.place) flow.current?.toPlace(landing.place, { focus: true });
      else if (landing.entry) flow.current?.toEntry(landing.entry, { focus: true });
      else if (matchMedia("(hover: hover)").matches) editor.current?.focus("end");
    });
    return () => cancelAnimationFrame(frame);
  }, [landing, talk.id, past]);

  const small = talk.jobs.filter(({ id }) => talk.panels.includes(id) && id !== talk.big).map(panelOf);
  return (
    <div className="sessions-chat" onKeyDown={finding.onKeyDown}><Conversation
      header={
        <ConversationHeader title={talk.title} detail={talk.project ?? "没有归到项目"} state={talk.state} onRename={onRename} menu={menu} onBack={sidebar.open ? undefined : () => sidebar.setOpen(true)}>
          <IconButton size="sm" icon="search" label="在对话里找" shortcut="Ctrl+F" pressed={finding.open} onClick={() => { if (finding.open) finding.hide(); else finding.show(); }} />
          <ConversationDetailsButton environment={talk.environment} changes={talk.changes} work={talk.jobs} open={open} onToggle={() => { if (inspector.open && talk.big) onMinimize(); else inspector.toggle(); }} />
        </ConversationHeader>
      }
      dock={<>
        {talk.archived && <Callout icon="archive" title="这段已经归档" actions={<Button size="sm" onClick={onUnarchive}>取消归档</Button>}>内容都在。发一句话，也会把它放回列表。</Callout>}
        {talk.state === "running" && <ActivityBar activity={{ id: talk.id, who: talk.helper, state: "running", now: talk.now ?? "在做", startedAt: talk.startedAt }} />}
        {waits && <ActivityBar activity={{ id: talk.id, who: talk.helper, state: "needs-you", now: talk.now ?? "等你决定" }} onAnswer={() => flow.current?.toEntry(waits, { focus: true })} />}
        <PromptComposer key={talk.id} editorRef={editor} draft={draft} onDraftChange={onDraft} activity={talk.state === "running" ? "running" : "idle"} onStop={onStop} onSubmit={({ text }) => onSend(text)} placeholder={`对${talk.helper.name}说`} />
      </>}>
      <ConversationFlow key={talk.id} ref={flow} entries={talk.entries} unreadFrom={talk.unreadFrom} onAnswer={onAnswer} onPermission={onPermission}
        earlier={talk.loading ? "loading" : past?.length ? "more" : "none"} onEarlier={() => void onPast()} onOpenPlace={onPaper} onOpenAttachment={({ id }, message) => onPaper({ entry: message, part: `attachment/${id}/text` })}
        empty={<ConversationEmpty title="从哪儿说起？" detail={talk.project ? `这一段归在“${talk.project}”里。` : "写一句就开始。标题会取自第一句话。"} />}>
        {finding.open && <ConversationFind {...finding.bar} entries={talk.entries} beyond={beyond} onReach={onPast} earlier={talk.loading ? "loading" : past?.length ? "more" : "none"} onEarlier={() => void onPast()} onWiden={onWiden} />}
        {/* 详情收起来，或者让给了放大的面板，缩小的就浮到这里。 */}
        {!open && <MinimizedPanels floating panels={small} corner={corner} onCornerChange={onCorner} onRestore={id => { onRestore(id); inspector.setOpen(true); }} onClose={onClosePanel} />}
      </ConversationFlow>
    </Conversation></div>
  );
}
