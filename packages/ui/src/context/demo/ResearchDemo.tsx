import { useEffect, useMemo, useRef, useState } from "react";
import { Button } from "../../foundation/Button.tsx";
import { ResearchProgress } from "../research/ResearchProgress.tsx";
import { ResearchReport } from "../research/Report.tsx";
import { ResearchPlanEditor, ResearchQuestions, ResearchSetup, type PlanStep } from "../research/Setup.tsx";
import { parseRuns, type Report, type ReportClaim, type ResearchPhase, type ResearchSource, type ResearchStep } from "../research/types.ts";
import { ago, day } from "./data.ts";
import { Segments } from "../../foundation/Segments.tsx";
import { Piece, useStand } from "./Kit.tsx";

const question = "展柜灯光多亮、什么色温，才不会让鸟类标本和蝶翅明显褪色？";

/* 标题、站点和数字都是为示例编的，不指向真实的文献。 */
const allSources: ResearchSource[] = [
  { id: "guide", kind: "paper", title: "自然标本展示照明指南（示例）", site: "示例标准机构", url: "https://example.org/guide", author: "示例工作组", publishedAt: ago(700 * day), state: "read", trust: "primary", quotes: [{ id: "lux", text: "对光最敏感的一类材料，展示照度建议不超过 50 勒克斯，并限制全年累计曝光量。", locator: "第 4.2 节" }, { id: "dose", text: "累计曝光量比瞬时照度更能预测褪色。", locator: "第 4.3 节" }] },
  { id: "wing", kind: "paper", title: "蝶翅结构色与色素色的光老化比较（示例）", site: "示例期刊", url: "https://example.org/wing", author: "周某等", publishedAt: ago(420 * day), state: "read", trust: "primary", quotes: [{ id: "structure", text: "结构色样本在同等曝光后色差明显小于色素色样本。", locator: "图 3" }] },
  { id: "led", kind: "web", title: "博物馆 LED 改造经验（示例）", site: "museum-light.example", url: "https://example.org/led", publishedAt: ago(200 * day), state: "read", trust: "secondary", quotes: [{ id: "cct", text: "我们把色温从 4000K 降到 3000K，观众反而觉得羽毛的颜色更自然。" }] },
  { id: "blog", kind: "web", title: "LED 完全不伤标本（示例）", site: "blog.example", url: "https://example.org/blog", publishedAt: ago(900 * day), state: "read", trust: "weak", quotes: [{ id: "none", text: "LED 没有紫外线，所以想开多亮都行。" }] },
  { id: "log", kind: "data", title: "馆内展柜照度记录 2025", site: "项目知识", state: "read", trust: "primary", quotes: [{ id: "now", text: "三号柜平均 138 勒克斯，每天开灯 11 小时。", locator: "第 12 行" }] },
  { id: "shop", kind: "web", title: "展柜灯具选购（示例）", site: "shop.example", url: "https://example.org/shop", state: "rejected", reason: "卖灯的商家写的，没有给出数据来源。" },
  { id: "gone", kind: "web", title: "羽毛褪色实验记录（示例）", site: "archive.example", url: "https://example.org/gone", state: "failed", reason: "页面已经不在了。" },
];

const report: Report = {
  title: "展柜照明：先控制总量，再谈亮度",
  took: 11 * 60_000 + 24_000, finishedAt: ago(35),
  summary: parseRuns("最敏感的羽毛和色素色蝶翅，照度控制在 **50 勒克斯以内**，并且给每年的总曝光设一个上限。[^guide#lux][^guide#dose] 三号柜现在是这个数的两倍多，应该先改。[^log#now]"),
  blocks: [
    { id: "b1", kind: "heading", level: 2, text: "亮度只是一半" },
    { id: "b2", kind: "paragraph", runs: parseRuns("决定褪色的是累计曝光，不是某一刻有多亮。[^guide#dose] 同样的标本，灯暗一半但多开一倍时间，结果差不多。所以下班后关灯、没人时自动调暗，和换灯一样有用。") },
    { id: "b3", kind: "heading", level: 2, text: "不同标本差别很大" },
    { id: "b4", kind: "paragraph", runs: parseRuns("闪蝶那种会变的蓝色来自翅面的微小结构，比色素形成的颜色耐光。[^wing#structure] 反过来，黄色和红褐色的羽毛要优先保护。") },
    { id: "b5", kind: "table", caption: "建议的分级", head: ["标本", "照度", "每天开灯"], rows: [[["黄色、红褐色羽毛"], parseRuns("50 勒克斯以内[^guide#lux]"), ["不超过 6 小时"]], [["结构色蝶翅"], ["可以放宽到 100 勒克斯"], ["不超过 8 小时"]], [["骨骼、矿物"], ["150 勒克斯"], ["不限"]]] },
    { id: "b6", kind: "heading", level: 3, text: "色温" },
    { id: "b7", kind: "paragraph", runs: parseRuns("3000K 的暖光观感更自然，但这只有一个馆的经验，还没有找到对照实验。[^led#cct]") },
    { id: "b8", kind: "note", tone: "warning", runs: parseRuns("有文章说 LED 没有紫外线，所以可以随便开。[^blog#none] 这和指南不一致：可见光本身也会造成褪色。[^guide#dose]") },
    { id: "b9", kind: "heading", level: 2, text: "接下来做什么" },
    { id: "b10", kind: "list", ordered: true, items: [parseRuns("三号柜先降到 50 勒克斯，开灯时间减到 6 小时。[^log#now]"), ["给每个柜子记累计曝光，每季度看一次。"], ["选两件重复标本做半年对照，补上色温这一块的证据。"]] },
  ],
};

const claims: ReportClaim[] = [
  { id: "c1", text: "累计曝光比瞬时照度更能预测褪色", status: "verified", support: [{ source: "guide", quote: "dose" }, { source: "wing" }], block: "b2" },
  { id: "c2", text: "LED 不会造成褪色", status: "disputed", support: [{ source: "blog", quote: "none" }], oppose: [{ source: "guide", quote: "dose" }], note: "反对的一方是原始出处，报告采用了它的说法。", block: "b8" },
  { id: "c3", text: "3000K 比 4000K 更合适", status: "single", support: [{ source: "led", quote: "cct" }], block: "b7" },
  { id: "c4", text: "结构色蝶翅可以放宽到 100 勒克斯", status: "unsupported", note: "方向有依据，但具体数字是推算的。", block: "b5" },
];

const outline: Omit<ResearchStep, "state">[] = [
  { id: "s1", title: "找权威的照明标准", note: "找到一份专门讲自然标本的指南", queries: ["自然标本 展示照度 标准", "specimen display lighting lux limit"], sources: ["guide", "shop"] },
  { id: "s2", title: "羽毛和蝶翅各自有多怕光", note: "结构色和色素色差别很大", queries: ["蝶翅 结构色 光老化"], sources: ["wing", "gone"] },
  { id: "s3", title: "别的馆怎么做", queries: ["博物馆 LED 改造 色温"], sources: ["led", "blog"] },
  { id: "s4", title: "对照我们自己的展柜", sources: ["log"] },
];

type Step = "setup" | "questions" | "plan" | "run" | "report";

export function ResearchDemo() {
  const { act, say } = useStand();
  const [step, setStep] = useState<Step>("report");
  const [tick, setTick] = useState(0);
  const [halt, setHalt] = useState<"paused" | "interrupted">();
  const [began, setBegan] = useState(0);
  const [plan, setPlan] = useState<PlanStep[]>(outline.map((each) => ({ id: each.id, text: each.title })));
  const [kept, setKept] = useState(false);
  const [sources, setSources] = useState(allSources);
  const [checks, setChecks] = useState(claims);
  const [writing, setWriting] = useState<number>();
  const timer = useRef<ReturnType<typeof setInterval>>(undefined);
  useEffect(() => {
    if (step !== "run" || halt) return;
    timer.current = setInterval(() => setTick((now) => now + 1), 900);
    return () => clearInterval(timer.current);
  }, [step, halt]);
  // 走完四步就开始写，报告一段段出来
  useEffect(() => { if (step === "run" && tick >= 13) { setStep("report"); setWriting(0); } }, [step, tick]);
  useEffect(() => {
    if (writing === undefined) return;
    if (writing >= report.blocks.length) { setWriting(undefined); return; }
    const wait = setTimeout(() => setWriting(writing + 1), 420);
    return () => clearTimeout(wait);
  }, [writing]);
  const begin = () => { setTick(0); setHalt(undefined); setBegan(Date.now()); setStep("run"); };
  const at = Math.min(outline.length, Math.floor(tick / 3));
  const steps = outline.map((each, index): ResearchStep => index < at ? { ...each, state: "done" } : index === at ? { ...each, note: undefined, state: "working", sources: each.sources?.slice(0, tick % 3) } : { id: each.id, title: each.title, state: "waiting" });
  const seen = new Set(steps.flatMap((each) => each.sources ?? []));
  const found = allSources.filter((source) => seen.has(source.id)).map((source) => (steps[at]?.sources?.includes(source.id) && source.state === "read" ? { ...source, state: "reading" as const } : source));
  const phase: ResearchPhase = halt ?? (tick === 0 ? "planning" : at >= outline.length ? "writing" : tick % 3 === 0 ? "searching" : "reading");
  const shown = useMemo<Report>(() => (writing === undefined ? report : { ...report, took: undefined, finishedAt: undefined, blocks: report.blocks.slice(0, writing) }), [writing]);
  return (
    <>
      <div className="du-context-actions du-context-demo-steps">
        <Segments label="研究进行到" value={step} onChange={(next) => { if (next === "run") begin(); else setStep(next); }} options={[{ value: "setup", label: "提问" }, { value: "questions", label: "确认" }, { value: "plan", label: "计划" }, { value: "run", label: "进行" }, { value: "report", label: "报告" }]} />
        <span className="du-context-note">可以从头走一遍，也可以直接跳。示例里的来源和数字都是编的。</span>
      </div>
      {step === "setup" && <Piece wide name="ResearchSetup" note="不写问题、去掉全部来源或写错网址，都会就地提示"><ResearchSetup defaultValue={{ question }} estimates={{ quick: "几个来源", standard: "十几个来源", deep: "几十个来源" }} onStart={async (request) => { await act(`onStart(${request.depth}, ${request.places.join("、")})`); setStep("questions"); }}
        places={[{ id: "web", label: "网上", description: "公开的网页和论文", icon: "globe" }, { id: "project", label: "项目知识", description: "27 份资料", icon: "book" }, { id: "past", label: "以前的对话", icon: "chats" }, { id: "drive", label: "共享盘", icon: "cloud", blocked: "还没连接" }]} /></Piece>}
      {step === "questions" && <Piece wide name="ResearchQuestions" note="点选、自己写或整个跳过"><ResearchQuestions onSkip={async () => { await act("onSkip()", 200); setStep("plan"); }} onAnswer={async (answers) => { await act(`onAnswer(${Object.keys(answers).length} 题)`); setStep("plan"); }} questions={[{ id: "q1", text: "结果用来做什么？", options: ["给新展柜定标准", "改现有的展柜", "写进手册"] }, { id: "q2", text: "主要是哪些标本？", many: true, options: ["鸟类", "蝴蝶", "植物", "矿物"] }, { id: "q3", text: "预算或工期有没有限制？" }]} /></Piece>}
      {step === "plan" && <Piece wide name="ResearchPlanEditor" note="回车加一步，空行退格删掉；拖左边的把手，或聚焦后按上下键"><ResearchPlanEditor steps={plan} onChange={setPlan} onStart={async () => { await act(`onStart(${plan.length} 步)`, 300); begin(); }} /></Piece>}
      {step === "run" && (
        <Piece wide name="ResearchProgress" note="会自己往前走。试试暂停、换方向，或模拟断线再接着来">
          <div className="du-context-stack">
            <div className="du-context-actions"><Button size="sm" disabled={Boolean(halt)} onClick={() => setHalt("interrupted")}>模拟断线</Button></div>
            <ResearchProgress question={question} phase={phase} steps={steps} sources={found} startedAt={began} finishedAt={halt ? began + tick * 900 : undefined} error={halt === "interrupted" ? "电脑休眠时断开了。" : undefined} now={phase === "reading" ? `正在读 ${found.at(-1)?.title ?? ""}` : undefined} onOpenSource={(source) => say(`onOpenSource(${source.title})`)}
              onPause={async () => { await act("onPause()", 200); setHalt("paused"); }} onResume={async () => { await act("onResume()", 300); setHalt(undefined); }} onStop={async () => { await act("onStop()", 200); setStep("plan"); }} onFinish={async () => { await act("onFinish()", 300); setStep("report"); setWriting(0); }} onSteer={(text) => act(`onSteer(${text})`, 300)} />
          </div>
        </Piece>
      )}
      {step === "report" && (
        <Piece wide name="ResearchReport" note="停在编号上看原话，点开后左右翻；“核对”里先列出没依据和有分歧的">
          <ResearchReport report={shown} writing={writing !== undefined} sources={sources} claims={writing === undefined ? checks : undefined} kept={kept} onKeep={async () => { await act("onKeep()"); setKept(true); }} onContinue={() => setStep("setup")} exports={[{ id: "md", label: "Markdown" }, { id: "docx", label: "Word" }, { id: "pdf", label: "PDF" }]} onExport={(format, text) => act(`onExport(${format}, ${text.length} 字)`)} onOpenSource={(source) => say(`onOpenSource(${source.title})`)}
            onExcludeSource={async (source, excluded) => { await act(`onExcludeSource(${source.title})`, 300); setSources((old) => old.map((each) => (each.id === source.id ? { ...each, state: excluded ? "rejected" : "read", reason: excluded ? "你说不要用它。" : undefined } : each))); }}
            onRecheck={async (claim) => { await act("onRecheck()", 1200); setChecks((old) => old.map((each) => (each.id === claim.id ? { ...each, note: "又查了一遍，没有新的依据。" } : each))); }} />
        </Piece>
      )}
    </>
  );
}
