import { useMemo, useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { Badge } from "../../foundation/status.tsx";
import { Text } from "../../foundation/text.tsx";
import { Segmented } from "../../forms/index.ts";
import { ExtensionCatalog, PluginStages, pluginItem, pluginsOf, ServiceDesk, useServiceLog, type LayerNow, type PluginEntry, type ServiceStand } from "../index.ts";
import "./demo.css";

/* 六份写好的读数，按先后放。字段和道衍 VIEWS 里 extensions 那一行一样。 */

const garden = "act.garden@1", prune = "act.prune@1", closed = "session.closed@1";
const opened = Date.now() - 6 * 60_000, look = (n: number) => opened + n * 45_000;

interface Reading { note: string; plugins: PluginEntry[] }
interface Shape { warden?: LayerNow; journal?: LayerNow; says?: string; near?: LayerNow; scribe?: PluginEntry[] }

const gate = (had: number, inHand = 0, waiting = 0, at?: number): ServiceStand => ({ does: "intercepts", kinds: [garden], had, inHand, waiting, lastAt: at });
const bed = (had: number, at?: number): ServiceStand => ({ does: "takes", kinds: [garden], had, inHand: 0, waiting: 0, lastAt: at });
const facts = (had: number, at?: number): LayerNow => ({ attached: true, untaken: [], stands: [{ does: "follows", kinds: [closed], had, inHand: 0, waiting: 0, lastAt: at }] });
const works = (turns: number): LayerNow => ({ attached: true, stands: [], untaken: [], turns });
const replacing: PluginEntry[] = [
  { name: "口述转写", version: "1.1", state: "leaving", layers: [{ contract: "formats" }] },
  { name: "口述转写", version: "1.2", state: "next", layers: [{ contract: "formats" }, { contract: "displays" }] },
];

const list = ({ warden, journal, says = "已记下 24 条。", near, scribe = replacing }: Shape): PluginEntry[] => [
  { name: "温室管家", version: "2.0", state: "running", layers: [{ contract: "services", name: "warden", now: warden }] },
  { name: "手札", version: "2.1", state: "running", layers: [{ contract: "services", name: "journal", says, saidAt: opened, now: journal }, { contract: "displays", name: "journal" }] },
  { name: "近岸模型", version: "1.3", state: "running", layers: [{ contract: "drivers", name: "near", now: near }] },
  ...scribe,
];

const readings: Reading[] = [
  { note: "刚打开设置，还没有读数。启用了几个看得到，在不在工作还说不出。", plugins: list({}) },
  { note: "有了第一份读数。温室管家没有界面，照样说得清它站在哪里。", plugins: list({ warden: { attached: true, stands: [gate(0), bed(0)], untaken: [prune] }, journal: facts(0), near: works(0) }) },
  { note: "拦截手上一件，后面又来两件。点“定位”看是谁拿着。", plugins: list({ warden: { attached: true, stands: [gate(1, 1, 2, look(2)), bed(0)], untaken: [prune] }, journal: facts(0), near: works(1) }) },
  { note: "拦截办完手上那件就撤下了，在等的两件直接往下送。接收共收到三件。", plugins: list({ warden: { attached: true, stands: [bed(3, look(3))], untaken: [prune] }, journal: facts(1, look(3)), says: "已记下 25 条。", near: works(0) }) },
  { note: "插件仍是启用的，服务的连接却没有了。", plugins: list({ warden: { attached: false, stands: [], untaken: [garden, prune] }, journal: facts(1, look(3)), says: "已记下 25 条。", near: works(0) }) },
  { note: "重新启动之后件数从头算，换上的新版本也生效了。", plugins: list({
    warden: { attached: true, stands: [gate(0), bed(0), { ...bed(0), kinds: [prune] }], untaken: [] }, journal: facts(0), says: "已记下 25 条。", near: works(0),
    scribe: [{ name: "口述转写", version: "1.2", state: "running", layers: [{ contract: "formats" }, { contract: "displays", name: "scribe" }] }],
  }) },
];

function Playing({ onRestart }: { onRestart: () => void }) {
  const [at, go] = useState(0), [look_, setLook] = useState<"desk" | "cards">("desk");
  const { note, plugins } = readings[at]!, last = at === readings.length - 1;
  const log = useServiceLog(plugins, { at: look(at) });
  const cards = useMemo(() => pluginsOf(plugins).map((plugin) => ({ plugin, item: pluginItem(plugin) })), [plugins]);
  return <>
    <div className="du-preferences-demo-readings">
      <Badge tone="warning">写好的读数</Badge>
      <Button size="sm" icon={last ? "refresh" : "chevronRight"} onClick={() => (last ? onRestart() : go(at + 1))}>{last ? "从头来" : "下一份读数"}</Button>
      <Segmented size="sm" aria-label="看法" value={look_} onValueChange={setLook} options={[{ value: "desk", label: "检查台" }, { value: "cards", label: "扩展卡" }]} />
      <Text size="sm" tone="subtle" role="status">{at + 1}/{readings.length} · {note}</Text>
    </div>
    {look_ === "desk" ? <ServiceDesk plugins={plugins} log={log} defaultTarget={{ plugin: "温室管家" }} />
      : <ExtensionCatalog items={cards.map(({ item }) => item)} onAction={() => undefined} details={({ id }) => <PluginStages plugin={cards.find(({ item }) => item.id === id)!.plugin} />} />}
  </>;
}

export function ServicesExample() {
  const [round, restart] = useState(0);
  return <Playing key={round} onRestart={() => restart(round + 1)} />;
}
