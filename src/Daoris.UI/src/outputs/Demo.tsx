import { useCallback, useEffect, useRef, useState } from "react";
import type { ConversationFlowHandle, Quote } from "../conversation/index.ts";
import { Segmented } from "../forms/index.ts";
import { Button } from "../foundation/button.tsx";
import { StatusDot } from "../foundation/status.tsx";
import { recordLines, statsLines } from "./demo/data.ts";
import { ShelfDemo } from "./demo/shelf.tsx";
import { States } from "./demo/states.tsx";
import { sessions, useStory, type Mode, type Session } from "./demo/story.ts";
import { Talk } from "./demo/talk.tsx";
import { isOutputLive, OutputLayout, OutputsProvider, type OutputItem, type OutputLoadRequest, type OutputPiece } from "./index.ts";
import "./demo/demo.css";

type View = Mode | "states" | "shelf";
const views: readonly { value: View; label: string }[] = [{ value: "working", label: "工作中" }, { value: "wrapped", label: "收尾" }, { value: "states", label: "各种情况" }, { value: "shelf", label: "结果与文件" }];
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
      onOpenPlace={(item) => onSay(`打开 ${item.place}`)} onOpenFile={(path, line) => onSay(`打开 ${path}${line ? ` 第 ${line} 行` : ""}`)} onOpenUrl={(url) => onSay(`打开 ${url}`)}
    >
      <OutputLayout defaultWidth={540}>
        <Talk key={session} title={about.title} detail={about.detail} hint={session === "review" ? "接着说，例如「加一段给志愿者的感谢」" : "接着说，例如「把水电重新量一遍」"} entries={story.scenes[session].entries} activity={story.doing[session]} flow={flows[session]}
          quote={quotes[session]} onQuote={(next) => quote(session, next)} onSend={(text) => story.send(session, text, quotes[session])} onStop={() => story.halt(session)} onSay={onSay} />
      </OutputLayout>
    </OutputsProvider>
  );
}

/** 两个会话、一段完整的经过。内容是编的，操作都是真的；没有命令真的运行，也不写文件。 */
export default function Demo({ initialSection }: { initialSection?: string }) {
  const [view, setView] = useState<View>(() => views.find(({ value }) => value === initialSection)?.value ?? "working");
  const [round, setRound] = useState(0), [session, setSession] = useState<Session>("review");
  const [live, setLive] = useState<Record<Session, boolean>>({ review: false, kitchen: false });
  const [said, setSaid] = useState<{ words: string; n: number }>();
  const say = useCallback((words: string) => setSaid((was) => ({ words, n: (was?.n ?? 0) + 1 })), []);
  useEffect(() => { if (!said) return; const timer = setTimeout(() => setSaid(undefined), 2600); return () => clearTimeout(timer); }, [said]);
  return (
    <div className="du-outputs-demo">
      <header>
        <nav className="du-outputs-demo-sessions" aria-label="会话">
          {view !== "states" && view !== "shelf" && sessions.map((one) => (
            <Button key={one.id} size="sm" variant="ghost" aria-current={one.id === session ? "page" : undefined}
              trailing={live[one.id] ? <StatusDot tone="accent" size={6} live label="有事在进行" /> : undefined}
              onClick={() => setSession(one.id)}>
              {one.title}
            </Button>
          ))}
        </nav>
        {view === "working" && <Button size="sm" variant="ghost" icon="refresh" onClick={() => { setRound(round + 1); setSession("review"); }}>重演一遍</Button>}
        <Segmented<View> size="sm" aria-label="看哪一段" value={view} onValueChange={(next) => { setView(next); setSession("review"); }} options={views} />
      </header>
      <main>{view === "states" ? <States onSay={say} /> : view === "shelf" ? <ShelfDemo onSay={say} /> : <Desk key={`${view}-${round}`} mode={view} session={session} onLive={setLive} onSay={say} />}</main>
      <p className="du-outputs-demo-said" role="status" data-shown={said ? true : undefined}>{said?.words}</p>
    </div>
  );
}
