/* 自定义种类、晚到的画法、读不懂和画出错。旁边的表格始终是同一张，排好的次序不受影响。 */
import { lazy, useCallback, useMemo, useState } from "react";
import { Button, ButtonGroup, Heading, InlineCode, Row, Stack, Text } from "../../foundation/index.ts";
import { DisplayPanel, DisplayProvider, type Display, type DisplayBlock, type DisplayProblem, type DisplayRendererEntry } from "../index.ts";
import { custom, relations, vote } from "./custom.tsx";
import { ago, opened, shore } from "./scene.ts";
import { standard } from "./standard.tsx";

type Late = "none" | "pending" | "broken" | "here";
type Health = "fine" | "unread" | "threw";

const wait = (ms: number) => new Promise<void>((done) => { setTimeout(done, ms); });
const lateChoices: [Late, string][] = [["none", "还没有"], ["pending", "正在来"], ["broken", "取不到"], ["here", "到了"]];
const healthChoices: [Health, string][] = [["fine", "正常"], ["unread", "数据读不懂"], ["threw", "画的时候出错"]];
const reasons: Record<DisplayProblem["reason"], string> = { unknown: "没有画法", unread: "读不懂", threw: "画出错" };

const ways: Record<Late, () => DisplayRendererEntry> = {
  none: () => undefined,
  pending: () => "pending",
  broken: () => ({ Draw: lazy(() => wait(500).then(() => { throw new Error("没有取到画法的文件"); })) }),
  here: () => ({ read: relations.read, Draw: lazy(() => wait(900).then(() => ({ default: relations.Draw }))) }),
};

const table: DisplayBlock = { kind: "table", key: "stations", data: {
  caption: "水尺", columns: [{ title: "站" }, { title: "读数", align: "end" }, { title: "读于" }],
  rows: [["北礁", 3.4, 12], ["渔港", 1.2, 4], ["河口", 2.6, 31], ["南湾", 0.8, 9]].map(([name, metres, minutes]) => (
    { cells: [name, { kind: "tide.stake", data: { metres }, text: `${metres} 米` }, { kind: "time", data: { at: ago(Number(minutes)) } }] })),
} };

const stakes: Record<Health, unknown> = { fine: { metres: 3.4 }, unread: { metres: "三米四" }, threw: { metres: -2 } };

const materials: readonly DisplayBlock[] = [
  { kind: "columns", items: [
    { kind: "shore.compare", text: "涨潮和退潮时的北礁。", data: { before: shore(0.2), after: shore(1.2, "#e9dfd2"), labels: ["退潮", "涨潮"] } },
    { kind: "shore.recording", text: "渔民口述，四分十二秒。", data: { seconds: 252, peaks: Array.from({ length: 160 }, (_, at) => Math.abs(Math.sin(at / 5) * Math.cos(at / 17)) * 0.85 + 0.08), markers: [{ at: 48, label: "说到大潮" }, { at: 171, label: "旧码头的位置" }] } },
  ] },
  { kind: "tide.countdown", text: "下次高潮在二十五分钟后。", data: { label: "离下次高潮", from: new Date(opened - 35 * 60_000).toISOString(), to: new Date(opened + 25 * 60_000).toISOString() } },
  { kind: "shore.vote", text: "封面用哪一张，还没定。", data: { question: "封面用哪一张？", options: [{ id: "low", text: "退潮的北礁" }, { id: "high", text: "涨潮的渔港" }] } },
];

export function Workshop() {
  const [late, setLate] = useState<Late>("none");
  const [health, setHealth] = useState<Health>("fine");
  const [picked, pick] = useState<string>();
  const [problems, setProblems] = useState<{ id: number; text: string }[]>([]);

  const cast = useCallback(async (id: string) => { await wait(400); pick(id); }, []);
  // 映射换一份，晚到的那种就地接上，其余的块不动。
  const renderers = useMemo(() => ({ ...standard, ...custom, "shore.vote": vote(picked, cast), "shore.relations": ways[late]() }), [late, picked, cast]);

  const broken = useMemo<Display>(() => ({
    id: "health", title: "水尺", icon: "chart", summary: "一块出错，表格照常", state: "live", updatedAt: opened, source: { name: "潮位站" },
    blocks: [{ kind: "tide.stake", text: "北礁现在三米四。", data: stakes[health] }, table],
  }), [health]);
  const arriving = useMemo<Display>(() => ({
    id: "late", title: "材料之间的关系", icon: "branch", summary: "画法比内容晚到", updatedAt: opened, source: { name: "资料室" },
    blocks: [{ kind: "shore.relations", text: "“潮池”用到两份材料：北礁站的水位记录，和渔民的口述录音。", data: { name: "潮池", inside: [{ name: "水位记录", note: "北礁站", inside: [{ name: "大潮前后" }] }, { name: "口述录音", note: "四分十二秒", inside: [] }] } }],
  }), []);
  const own = useMemo<Display>(() => ({ id: "own", title: "今日素材", icon: "image", summary: "四种自定义的块", updatedAt: opened, source: { name: "图鉴编辑部", to: "https://example.org/shore" }, blocks: materials }), []);

  return (
    <DisplayProvider renderers={renderers}
      onProblem={({ reason, block, error }) => setProblems((all) => [{ id: (all[0]?.id ?? 0) + 1, text: `${reasons[reason]} · ${block?.kind ?? "面板"}${error instanceof Error ? ` · ${error.message}` : ""}` }, ...all].slice(0, 5))}
      onRetry={async ({ block }) => {
        // 按“重试”时，宿主重新取一次画法。这一次取到了。
        if (block?.kind !== "shore.relations") return;
        await wait(500);
        setLate("here");
      }}>
      <div className="du-displays-demo-workshop">
        <Stack gap={3}>
          <Row wrap justify="between">
            <Heading level={2} size="md">出错与恢复</Heading>
            <ButtonGroup label="来源送来的数据" size="sm">{healthChoices.map(([id, name]) => <Button key={id} aria-pressed={health === id} onClick={() => setHealth(id)}>{name}</Button>)}</ButtonGroup>
          </Row>
          <Text as="p" size="sm" tone="subtle" className="du-displays-demo-note">先按“读数”给表格排序，再切换上面的情形。读不懂时留着上一份；画出错时只换掉那一处，数据好了自动恢复。</Text>
          <DisplayPanel display={broken} />
        </Stack>
        <Stack gap={3}>
          <Row wrap justify="between">
            <Heading level={2} size="md">晚到的画法</Heading>
            <ButtonGroup label="画法到了没有" size="sm">{lateChoices.map(([id, name]) => <Button key={id} aria-pressed={late === id} onClick={() => setLate(id)}>{name}</Button>)}</ButtonGroup>
          </Row>
          <Text as="p" size="sm" tone="subtle" className="du-displays-demo-note">没有画法时先看文字。取不到时按“重试”，由宿主再取一次。</Text>
          <DisplayPanel display={arriving} />
        </Stack>
        <Stack gap={3} className="du-displays-demo-wide">
          <Heading level={2} size="md">自己起名的种类</Heading>
          <DisplayPanel display={own} />
        </Stack>
        <Stack gap={2} className="du-displays-demo-wide">
          <Heading level={2} size="md">宿主收到的问题</Heading>
          {problems.length === 0 ? <Text size="sm" tone="subtle">还没有。</Text>
            : <ol className="du-displays-demo-log">{problems.map(({ id, text }) => <li key={id}><InlineCode>onProblem</InlineCode> {text}</li>)}</ol>}
        </Stack>
      </div>
    </DisplayProvider>
  );
}
