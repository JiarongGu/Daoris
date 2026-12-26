import type { Meta } from "@storybook/react-vite";
import { useEffect, useRef, useState } from "react";
import { action } from "storybook/actions";
import type { ConversationFlowHandle, Quote } from "../conversation/index.ts";
import { Button } from "../foundation/Button.tsx";
import { StatusDot } from "../foundation/Status.tsx";
import { recordLines, statsLines } from "./demo/data.ts";
import { Reply as ReplyPage } from "./demo/Reply.tsx";
import { ShelfDemo } from "./demo/ShelfDemo.tsx";
import { States as StatesPage } from "./demo/States.tsx";
import { sessions, useStory, type Mode, type Session } from "./demo/story.ts";
import { Talk } from "./demo/Talk.tsx";
import { isOutputLive, OutputLayout, OutputsProvider, type OutputItem, type OutputLoadRequest, type OutputPiece } from "./index.ts";
import "./demo/demo.css";

const roomy = () => typeof matchMedia === "undefined" || matchMedia("(min-width: 900px)").matches;

/** 完整的内容放在“文件”里，要看时才取。 */
async function load(item: OutputItem, { part, signal }: OutputLoadRequest): Promise<OutputPiece | undefined> {
  await new Promise((done) => setTimeout(done, part === "whole" ? 900 : 400));
  signal.throwIfAborted();
  if (part === "whole" && item.session === "review" && item.id === "stats") return { content: { type: "terminal", text: statsLines.join("\n") } };
  if (part === "whole" && item.session === "review" && item.id === "read") return { content: { type: "code", path: "借阅记录-2025.csv", text: recordLines.join("\n") } };
  return undefined;
}

function Desk({ mode, session, onLive, onSay }: { mode: Mode; session: Session; onLive: (live: Record<Session, boolean>) => void; onSay: (words: string) => void }) {
  const story = useStory(mode);
  const flows = { review: useRef<ConversationFlowHandle>(null), kitchen: useRef<ConversationFlowHandle>(null) };
  const [quotes, setQuotes] = useState<Partial<Record<Session, Quote>>>({});
  const { items } = story;
  const review = items.some((item) => item.session === "review" && isOutputLive(item)), kitchen = items.some((item) => item.session === "kitchen" && isOutputLive(item));
  useEffect(() => onLive({ review, kitchen }), [review, kitchen, onLive]);
  const quote = (of: Session, next: Quote | undefined) => setQuotes((all) => ({ ...all, [of]: next }));
  const about = sessions.find((one) => one.id === session)!;
  return (
    <OutputsProvider
      session={session} items={items} turns={story.turns} onLoad={load} onStop={story.stop} onRetry={story.retry}
      startView={(id) => ({ placement: roomy() ? "side" : "tucked", following: mode === "working" && id === "review" })}
      onReveal={(item) => flows[session].current?.toEntry(item.entry ?? item.turn, { mark: true, focus: true }) ?? false}
      onQuote={(item) => quote(session, { text: item.title, from: item.version ? `第 ${item.version} 版` : "产出" })}
      onSave={async (item) => { await new Promise((done) => setTimeout(done, 600)); onSay(`取回「${item.title}」，示例不写文件`); }}
      onOpenPlace={(item) => onSay(`打开 ${item.place}`)} onOpenFile={(path, line) => onSay(`打开 ${path}${line ? ` 第 ${line} 行` : ""}`)} onOpenLink={(url) => onSay(`打开 ${url}`)}
    >
      <OutputLayout defaultWidth={540}>
        <Talk key={session} title={about.title} description={about.description} hint={session === "review" ? "接着说，例如「加一段给志愿者的感谢」" : "接着说，例如「把水电重新量一遍」"} entries={story.scenes[session].entries} activity={story.doing[session]} flow={flows[session]}
          quote={quotes[session]} onQuote={(next) => quote(session, next)} onSend={(text) => story.send(session, text, quotes[session])} onStop={() => story.halt(session)} onSay={onSay} />
      </OutputLayout>
    </OutputsProvider>
  );
}

const say = action("宿主收到");

/** 两个会话、一段完整的经过。内容是编的，操作都是真的；没有命令真的运行，也不写文件。 */
function Story({ mode }: { mode: Mode }) {
  const [session, setSession] = useState<Session>("review");
  const [live, setLive] = useState<Record<Session, boolean>>({ review: false, kitchen: false });
  return (
    <>
      <header>
        <nav className="du-outputs-demo-sessions" aria-label="会话">
          {sessions.map((one) => (
            <Button key={one.id} size="sm" variant="ghost" aria-current={one.id === session ? "page" : undefined}
              end={live[one.id] ? <StatusDot tone="accent" size="sm" live label="有事在进行" /> : undefined} onClick={() => setSession(one.id)}>
              {one.title}
            </Button>
          ))}
        </nav>
      </header>
      <main><Desk mode={mode} session={session} onLive={setLive} onSay={say} /></main>
    </>
  );
}

export default { title: "组织/输出与交付", id: "outputs", decorators: [(Story) => <div className="du-outputs-demo"><Story /></div>] } satisfies Meta;

export const Working = { name: "工作中", render: () => <Story mode="working" /> };
export const Wrapped = { name: "收尾", render: () => <Story mode="wrapped" /> };
export const States = { name: "各种情况", render: () => <main><StatesPage onSay={say} /></main> };
export const Shelf = { name: "结果与文件", render: () => <main><ShelfDemo onSay={say} /></main> };
export const Reply = { name: "回答下面", render: () => <ReplyPage /> };
