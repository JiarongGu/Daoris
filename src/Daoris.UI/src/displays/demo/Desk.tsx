/* 一扇窗里的几个位置：右边一列、输入框上方一行、对话里一片。来源各自更新，换到另一个会话时跟着换。 */
import { useEffect, useMemo, useState } from "react";
import { Avatar, Button, Heading, InlineCode, Stack, Text, ToggleButton } from "../../foundation/index.ts";
import { TabStrip } from "../../navigation/index.ts";
import { DisplayProvider, DisplaySlot, DisplayStrip, DisplayTabs, type Display, type DisplayActionEvent, type DisplayState } from "../index.ts";
import { change, opened, placeName, places, proofing, quote, tide } from "./scene.ts";
import { standard } from "./standard.tsx";

interface Source { state: DisplayState; trouble?: string; step: number; at: number; gone?: boolean }

const wait = (ms: number) => new Promise<void>((done) => { setTimeout(done, ms); });
const doable: Record<DisplayState, Display["actions"]> = {
  live: ["stop", "dismiss"], idle: ["dismiss"], done: ["dismiss"], stopped: ["resume", "dismiss"], withdrawn: ["dismiss"],
};
const start: Record<string, Source> = {
  proof: { state: "live", step: 3, at: opened }, tide: { state: "live", step: 40, at: opened },
  quote: { state: "idle", step: 0, at: opened - 95 * 60_000 }, change: { state: "done", step: 0, at: opened - 18 * 60_000 },
};

/** 这里扮演来源和宿主：定时给出新的一份，收到事件后决定怎么做。 */
function useSources(running: boolean) {
  const [sources, setSources] = useState(start);
  const [asked, setAsked] = useState(0);
  const set = (id: string, patch: Partial<Source>) => setSources((all) => ({ ...all, [id]: { ...all[id], at: Date.now(), ...patch } }));
  useEffect(() => {
    if (!running) return;
    const timer = setInterval(() => setSources((all) => Object.fromEntries(Object.entries(all).map(([id, source]) =>
      [id, source.state === "live" ? { ...source, step: id === "proof" ? (source.step + 1) % 10 : source.step + 1, at: Date.now() } : source]))), 2000);
    return () => clearInterval(timer);
  }, [running]);
  const act = async ({ display, action }: DisplayActionEvent) => {
    await wait(500);
    switch (action) {
      case "stop": return set(display.id, { state: "stopped", trouble: undefined });
      case "resume": return set(display.id, { state: "live", trouble: undefined });
      case "dismiss": return set(display.id, { gone: true });
      case "refresh":
        setAsked(asked + 1);
        // 第一次故意失败，看原因写在哪里。
        if (asked === 0) throw new Error("印厂的网站没有回应，原来的报价还在。");
        return set(display.id, {});
      default: return undefined;
    }
  };
  return { sources, set, act };
}

export function Desk() {
  const [running, setRunning] = useState(true);
  const [place, setPlace] = useState(places[0].id);
  const [layout, setLayout] = useState<"list" | "tabs">("list");
  const [events, setEvents] = useState<{ id: number; name: string; text: string }[]>([]);
  const { sources, set, act } = useSources(running);
  const tell = (name: string, text: string) => setEvents((all) => [{ id: (all[0]?.id ?? 0) + 1, name, text }, ...all].slice(0, 6));
  const { proof, tide: water, quote: offer, change: patch } = sources;

  const displays = useMemo<Display[]>(() => {
    const done = Math.min(8, proof.step);
    const all: Display[] = [
      { id: "proof", slot: "side", place: "session/atlas", title: "图版校对", icon: "image", summary: done === 8 ? "全部核对完" : `${done} / 8，正在看下一张`, tone: done === 8 ? "success" : "neutral",
        state: proof.state, trouble: proof.trouble, updatedAt: proof.at, source: { name: "图鉴编辑部" }, blocks: proofing(proof.step), target: { to: "session/tide", label: "去潮位服务" }, actions: doable[proof.state] },
      { id: "tide", slot: "side", place: "session/tide", title: "实时水位", icon: "chart", summary: "北礁与渔港", state: water.state, trouble: water.trouble, updatedAt: water.at, source: { name: "潮位站", to: "https://example.org/tide" },
        blocks: tide(water.step), actions: water.state === "stopped" ? ["resume"] : ["stop"] },
      { id: "change", slot: "side", place: "session/tide", title: "读数的改动", icon: "diff", summary: "改了一行", tone: "success", state: patch.state, updatedAt: patch.at, source: { name: "代码助手" }, blocks: change },
      { id: "quote", slot: "side", title: "印厂报价", icon: "file", summary: "两家已回复", state: offer.state, updatedAt: offer.at, source: { name: "采购" }, blocks: quote,
        actions: ["refresh", { id: "ask", label: "再问一家", icon: "send" }, { id: "archive", label: "归档", icon: "archive" }] },
      { id: "export", slot: "composer", place: "session/atlas", title: "导出校样", summary: `${Math.min(100, proof.step * 11)}%`, state: proof.state === "live" ? "live" : "idle", updatedAt: proof.at,
        blocks: [{ kind: "progress", data: { gauges: [{ label: "已写入的页", done: Math.min(90, proof.step * 10), of: 90 }] } }] },
      { id: "room", slot: "composer", title: "用量", icon: "chart", summary: "还剩六成", updatedAt: opened, blocks: [{ kind: "share", data: { label: "本周还剩", value: 0.6, note: "周一早上重新计算" } }] },
    ];
    return all.filter(({ id }) => !sources[id]?.gone);
  }, [sources, proof, water, offer, patch]);

  const here = places.find((one) => one.id === place) ?? places[0];
  return (
    <DisplayProvider renderers={standard} displays={displays} place={place} onAction={(event) => { tell("onAction", `${event.display.title} · ${event.action}`); return act(event); }}
      onVisit={({ to, outside }) => { tell("onVisit", outside ? `在浏览器里打开 ${to}` : `去“${placeName(to)}”`); if (!outside && places.some((one) => one.id === to)) setPlace(to); return true; }}>
      <div className="du-displays-demo-tools">
        <TabStrip label="会话" variant="soft" value={place} onValueChange={setPlace} items={places.map(({ id, name }) => ({ id, label: name }))} />
        <TabStrip label="右边怎么排" variant="segment" size="sm" value={layout} onValueChange={(id) => setLayout(id as "list" | "tabs")} items={[{ id: "list", label: "一列" }, { id: "tabs", label: "一次一个" }]} />
        <ToggleButton size="sm" icon={running ? "pause" : "play"} pressed={!running} onPressedChange={(on) => setRunning(!on)}>暂停来源</ToggleButton>
      </div>
      <div className="du-displays-demo-desk">
        <main className="du-displays-demo-talk" aria-label={here.name}>
          <Heading level={2} size="md">{here.name}</Heading>
          <p className="du-displays-demo-asked">{here.asked}</p>
          <div className="du-displays-demo-said"><Avatar name="道衍" shape="square" size="sm" decorative /><p>{here.answered}</p></div>
          <div className="du-displays-demo-foot">
            <DisplaySlot name="composer">{(shown) => <DisplayStrip displays={shown} label="输入框上方" onOpenChange={(id) => tell("onOpenChange", id ? `点开 ${id}` : "关上小牌子")} />}</DisplaySlot>
            <div className="du-displays-demo-input" aria-hidden="true">继续说…</div>
          </div>
        </main>
        <aside className="du-displays-demo-side" aria-label="右侧">
          {layout === "list"
            ? <DisplaySlot name="side" onOpenChange={(_, { id, open, reason }) => tell("onOpenChange", `${open ? "打开" : "收起"} ${id}${reason === "escape" ? " · Esc" : ""}`)} />
            : <DisplaySlot name="side">{(shown) => <DisplayTabs displays={shown} onValueChange={(id) => tell("onValueChange", id)} />}</DisplaySlot>}
        </aside>
      </div>
      <div className="du-displays-demo-rig">
        <Stack gap={2}>
          <Heading level={2} size="sm">替来源做一件事</Heading>
          <div className="du-displays-demo-buttons">
            <Button size="sm" onClick={() => set("proof", { state: "stopped", trouble: "来源在第三次更新时退出了。", gone: false })}>中途退出</Button>
            <Button size="sm" onClick={() => set("proof", { state: "withdrawn", gone: false })}>撤回</Button>
            <Button size="sm" onClick={() => set("proof", { state: "live", trouble: undefined, step: 1, gone: false })}>重新给出</Button>
          </div>
          <Text size="xs" tone="subtle">都作用在“图版校对”上。先排序、展开“核对经过”，再看更新后还在不在。</Text>
        </Stack>
        <Stack gap={2}>
          <Heading level={2} size="sm">宿主收到的事件</Heading>
          {events.length === 0 ? <Text size="sm" tone="subtle">开合、操作和前往都会记在这里。</Text>
            : <ol className="du-displays-demo-log">{events.map(({ id, name, text }) => <li key={id}><InlineCode>{name}</InlineCode> {text}</li>)}</ol>}
        </Stack>
      </div>
    </DisplayProvider>
  );
}
