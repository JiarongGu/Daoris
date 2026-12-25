import { useEffect, useState } from "react";
import { ConversationProvider, type ConversationSize } from "./index";
import { LiveDemo } from "./demo/live";
import { EdgesPage, MessagesPage, TeamworkPage, ToolsPage } from "./demo/pieces";
import { ReadingPage } from "./demo/reading";
import "./demo/demo.css";

const pages = [["live", "完整对话", LiveDemo], ["reading", "长问答", ReadingPage], ["messages", "消息与推理", MessagesPage], ["tools", "工具与询问", ToolsPage], ["team", "交接与协作", TeamworkPage], ["edges", "边界状态", EdgesPage]] as const;
const sizes: [ConversationSize, string][] = [["small", "小"], ["medium", "中"], ["large", "大"]];

export default function Demo({ initialSection }: { initialSection?: string }) {
  const [page, setPage] = useState<(typeof pages)[number][0]>(() => pages.find(([id]) => id === initialSection)?.[0] ?? "live");
  const [size, setSize] = useState<ConversationSize>("medium"), [english, setEnglish] = useState(false), [said, setSaid] = useState<{ words: string; n: number }>();
  const Page = pages.find(([id]) => id === page)![2];
  useEffect(() => { if (!said) return; const timer = setTimeout(() => setSaid(undefined), 2600); return () => clearTimeout(timer); }, [said]);
  return <ConversationProvider size={size} locale={english ? "en" : "zh-CN"}><div className="du-conversation-demo" data-page={page}>
    <header><nav aria-label="示例">{pages.map(([id, name]) => <button key={id} type="button" aria-current={id === page ? "page" : undefined} onClick={() => setPage(id)}>{name}</button>)}</nav>
      <div role="group" aria-label="尺寸">{sizes.map(([id, name]) => <button key={id} type="button" aria-pressed={id === size} onClick={() => setSize(id)}>{name}</button>)}</div>
      <button type="button" aria-pressed={english} title="组件自己的字换成英文，示例里的话不变" onClick={() => setEnglish(!english)}>EN</button></header>
    <main><Page onSay={words => setSaid({ words, n: Date.now() })} /></main>
    <p className="du-conversation-demo-said" role="status" data-shown={said ? true : undefined}>{said?.words}</p>
  </div></ConversationProvider>;
}
