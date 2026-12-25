import { useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { FootLine, PromptComposer, PromptProvider } from "../../prompt/index.ts";
import { ContextWordsProvider, contextChinese } from "../core/words.tsx";
import { contextEnglish } from "../window/english.ts";
import { ContextBreakdown } from "../window/breakdown.tsx";
import { ContextGauge, type ContextAside, type ContextCompaction } from "../window/gauge.tsx";
import type { ContextUsage } from "../window/types.ts";
import { Segments } from "../../foundation/segments.tsx";
import { Piece, useStand } from "./kit.tsx";

type Known = "parts" | "partial" | "all" | "total" | "estimate" | "tight" | "full" | "size" | "none";

/* 同一份数据写两种语言，看长短不同的字怎么排。 */
function sample(en: boolean) {
  const say = (chinese: string, english: string) => (en ? english : chinese);
  const all: ContextUsage = {
    total: 301_900, limit: 600_000, reserved: 32_000, compactAt: 454_000, measured: "provider",
    shares: [
      { id: "setting", label: say("这个角色的工作方式", "How this role works"), tokens: 6200, hue: 2 },
      { id: "request", label: say("任务要求", "The request"), tokens: 3100, hue: 8, count: 3, parts: [{ id: "1", label: say("写完手册第二章“湿地的早晨”", "Finish chapter two, Morning on the marsh"), tokens: 1900 }, { id: "2", label: say("翠鸟放到最后一页", "Move the kingfisher to the last page"), tokens: 700 }, { id: "3", label: say("图注不超过二十字", "Keep captions under twenty words"), tokens: 500 }] },
      { id: "text", label: say("智能体写的", "What the agent wrote"), tokens: 48_500, hue: 6, count: 10, parts: Array.from({ length: 10 }, (_, at) => ({ id: String(at), label: say(`第 ${at + 1} 段的草稿`, `Draft of part ${at + 1}`), tokens: 7100 - at * 500 })) },
      { id: "result", label: say("操作结果", "Action results"), tokens: 171_000, hue: 5, count: 3, parts: [{ id: "1", label: say("馆藏图片说明，全文", "Picture notes of the whole collection"), tokens: 112_000, text: say("馆藏图片说明，全文\n一、芦苇荡的清晨，1987 年摄。\n二、翠鸟与浮萍，1992 年摄。", "Picture notes of the whole collection\n1. Morning in the reeds, 1987.\n2. Kingfisher and duckweed, 1992.") }, { id: "2", label: say("春季展览策划案", "Plan of the spring exhibition"), tokens: 41_000 }, { id: "3", label: say("开放时间与票价", "Opening hours and prices"), tokens: 18_000 }] },
      { id: "thought", label: say("思考", "Thoughts"), tokens: 22_800, hue: 7 },
    ],
    uncounted: [
      { id: "mcp", label: say("连接的服务", "Connected services"), items: [{ id: "1", label: say("共享盘", "Shared drive"), detail: say("你的", "yours") }, { id: "2", label: say("物候记录", "Season log"), detail: say("项目的", "the project's") }] },
      { id: "skills", label: say("技能", "Skills"), items: [{ id: "1", label: say("排版检查", "Layout check"), detail: say("你的", "yours") }] },
    ],
  };
  const at = (total: number): ContextUsage => ({ ...all, total });
  // 模型服务自己分了项。名称照它给的写，两种语言里都一样；会话内容的估算另成一段。
  const parts: ContextUsage = {
    ...all, split: "provider", contents: all.shares,
    shares: [
      { id: "messages", label: "Messages", tokens: 261_400, hue: 6 }, { id: "tools", label: "System tools", tokens: 18_600, hue: 2 }, { id: "memory", label: "Memory files", tokens: 9700, hue: 5 },
      { id: "agents", label: "Custom agents shared by the spring exhibition and the marsh survey teams", tokens: 6100, hue: 4 }, { id: "prompt", label: "System prompt", tokens: 4100, hue: 1 },
    ],
    deferred: [{ id: "mcp", label: "MCP tools (deferred)", tokens: 142_000 }, { id: "system", label: "System tools (deferred)", tokens: 17_000 }],
  };
  const usages: Record<Known, ContextUsage | undefined> = {
    parts, partial: { ...parts, total: undefined, shares: parts.shares.slice(0, 2), deferred: undefined }, size: { limit: all.limit, shares: [] },
    all, total: { total: all.total, limit: all.limit, measured: "provider", shares: [] }, estimate: { ...all, measured: "estimate", partial: true, total: 251_600 }, tight: at(438_000), full: at(571_000), none: undefined,
  };
  const asides: ContextAside[] = [
    { id: "cuts", title: say("压缩记录", "Compactions"), lines: [{ id: "1", label: say("第 21 轮 · 压缩了较长的结果", "Turn 21 · Long results shortened"), note: say("14 条内容", "14 entries") }] },
    { id: "quota", title: say("账号额度 · 工作", "Account allowance · Work"), lines: [
      { id: "5h", label: say("5 小时", "5 hours"), value: say("已用 41%", "41% used"), note: say("2 小时后重置", "Resets in 2 hours") },
      { id: "7d", label: say("7 天", "7 days"), value: say("已用 86%", "86% used"), note: say("3 天后重置", "Resets in 3 days"), tone: "warning" }] },
  ];
  return { usages, asides, name: say("远山 大 · 高", "Yuan Large · high"), folder: say("在 春季导览手册 中工作", "Works in spring-guide") };
}

/** 摆在真实的位置上：输入框下面靠右；对话结束、没有输入框时，这一行留在原处。 */
export function GaugeDemo() {
  const { act, say, status, stage, retry } = useStand();
  const [known, setKnown] = useState<Known>("parts");
  const [en, setEn] = useState(false);
  const [box, setBox] = useState(true);
  const [manual, setManual] = useState(false);
  const [compaction, setCompaction] = useState<ContextCompaction>();
  const { usages, asides, name, folder } = sample(en);
  const detail = stage === "empty" ? undefined : usages[known];
  // 按下先受理，过一会儿才有结果，和真实窗口一样分成两步。
  const compact = async () => {
    await act("onCompact()", 500);
    setCompaction({ state: "running", text: en ? "Compacting the conversation" : "正在压缩会话" });
    setTimeout(() => {
      setCompaction({ state: "done", text: en ? "Conversation compacted" : "已压缩会话", before: 438_000, after: 251_600 });
      setKnown("estimate");
    }, 1800);
  };
  // 点开之前只有模型服务报的数，和真实窗口一样。
  const usage = detail && known !== "estimate" ? { ...detail, shares: detail.split === "provider" ? detail.shares : [], contents: undefined, uncounted: undefined } : undefined;
  return (
    <Piece wide name="ContextGauge" note="点模型名字旁边的小条。再试试关掉输入框、换成英文、缩窄窗口。下面窄栏里是不带浮窗的 ContextBreakdown，同一份数">
      <div className="du-context-stack">
        <div className="du-context-row du-context-wrap">
          <Segments label="读数" value={known} onChange={setKnown} options={[{ value: "parts", label: "服务分了项" }, { value: "partial", label: "只报了几项" }, { value: "all", label: "总数加估算" }, { value: "total", label: "只有总数" }, { value: "estimate", label: "只有估算" }, { value: "tight", label: "快满" }, { value: "full", label: "放不下" }, { value: "size", label: "只有上限" }, { value: "none", label: "没有读数" }]} />
          <Segments label="语言" value={en ? "en" : "zh"} onChange={(next) => setEn(next === "en")} options={[{ value: "zh", label: "中文" }, { value: "en", label: "English" }]} />
          <Button size="sm" aria-pressed={box} onClick={() => setBox(!box)}>有输入框</Button>
          <Button size="sm" aria-pressed={manual} onClick={() => setManual(!manual)}>可以手动压缩</Button>
        </div>
        <PromptProvider locale={en ? "en" : "zh"}>
          <ContextWordsProvider words={en ? contextEnglish : contextChinese}>
            <div>
              {box && <PromptComposer onSubmit={({ text }) => say(`onSubmit(${text})`)} />}
              <FootLine end={<ContextGauge name={name} usage={usage} detail={status === "ready" ? detail : undefined} status={status} error={en ? "The sample refused it on purpose." : "示例里故意没有读到。"} onRetry={retry} asides={asides}
                onDetails={() => say("onDetails()")} onCompact={manual ? compact : undefined} compaction={manual ? compaction : undefined} />}>{folder}</FootLine>
            </div>
            {detail && <div className="du-context-demo-side"><ContextBreakdown usage={{ ...detail, contents: undefined, uncounted: undefined }} /></div>}
          </ContextWordsProvider>
        </PromptProvider>
      </div>
    </Piece>
  );
}
