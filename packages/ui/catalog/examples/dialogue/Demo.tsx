/*
  从提问到成稿的一整段：新会话、换模型、带材料、逐字回复、允许读取、暂停再继续、打开产物、就地修改、比较版本，再回到各自的草稿。
  界面全部来自组件库。这里只有两件事：把事件接到会话数据上，按拍放出 script.ts 里写好的回复。
*/
import { useEffect, useState } from "react";
import { ConversationList, type ConversationListItem } from "../../../src/conversation/index.ts";
import { Banner } from "../../../src/foundation/index.ts";
import { Workspace, useWorkspace } from "../../../src/navigation/index.ts";
import { draftText } from "../../../src/prompt/index.ts";
import { Chat, runState } from "./Chat.tsx";
import { PaperPane } from "./PaperPane.tsx";
import { firstTalks, newTalk, tick, type Talk } from "./script.ts";
import "./dialogue.css";

const summary = (talk: Talk, current: string): ConversationListItem => {
  const last = talk.entries.findLast(entry => entry.kind === "message");
  const draft = talk.id === current ? undefined : draftText(talk.draft).trim() || talk.attachments[0]?.name || talk.quotes[0]?.text;
  return {
    id: talk.id, title: talk.title, at: talk.at, state: runState[talk.state], unread: talk.unread, preview: last?.kind === "message" ? last.message.text : undefined,
    draft: !!draft, draftText: draft,
  };
};

function Talks({ talks, current, onOpen, onCreate, onRename }: { talks: Talk[]; current: string; onOpen: (id: string) => void; onCreate: () => void; onRename: (id: string, title: string) => void }) {
  const { leave } = useWorkspace()!;
  return <ConversationList preview items={talks.map(talk => summary(talk, current))} current={current} onRename={onRename} onOpen={id => { leave(); onOpen(id); }} onCreate={() => { leave(); onCreate(); }} />;
}

export default function Demo() {
  const [talks, setTalks] = useState(firstTalks), [current, setCurrent] = useState(talks[0]!.id), [opened, setOpened] = useState<Record<string, boolean>>({}), [focus, setFocus] = useState<{ entry?: string }>();
  const talk = talks.find(({ id }) => id === current)!, papers = talks.filter(({ paper }) => paper), running = talks.some(({ state }) => state === "running");
  const change = (id: string, how: (talk: Talk) => Talk) => setTalks(all => all.map(one => one.id === id ? how(one) : one));

  // 每个会话各走各的，不在眼前的停下来时记一条未读。
  useEffect(() => {
    if (!running) return;
    const timer = setInterval(() => setTalks(all => all.map(one => {
      const next = tick(one);
      return next.state !== one.state && one.id !== current ? { ...next, unread: 1 } : next;
    })), 70);
    return () => clearInterval(timer);
  }, [running, current]);

  const go = (id: string) => { setCurrent(id); change(id, one => ({ ...one, unread: 0 })); setFocus({}); };
  const create = () => {
    const blank = talks.find(one => !one.entries.length) ?? newTalk({ choice: talk.choice });
    if (!talks.includes(blank)) setTalks(all => [blank, ...all]);
    go(blank.id);
  };

  return (
    <div className="dialogue">
      <Workspace banner={<Banner icon="info">本地演示 · 选一句开场白并发送，点开成稿卡片后可以改写、对比和恢复版本。内容和工具结果均为模拟。</Banner>}
        sidebar={<Talks talks={talks} current={current} onOpen={go} onCreate={create} onRename={(id, title) => change(id, one => ({ ...one, title }))} />} sidebarRoom={{ default: 248 }}
        // 每个会话的产物都留着，切走再回来，看到哪里、改到一半的源文都在。
        inspector={papers.length > 0 && papers.map(one => <div key={one.id} className="dialogue-paper" hidden={one !== talk}>
          <PaperPane talk={one} paper={one.paper!} onChange={how => change(one.id, how)} onReturn={entry => setFocus({ entry })} /></div>)}
        inspectorOpen={!!opened[current] && !!talk.paper} onInspectorOpenChange={open => setOpened(old => ({ ...old, [current]: open }))} inspectorRoom={{ default: 540, min: 360, max: 860 }}>
        <Chat talk={talk} focus={focus} onChange={how => change(current, how)} />
      </Workspace>
    </div>
  );
}
