import { useMemo, useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { Badge } from "../../foundation/status.tsx";
import { Text } from "../../foundation/text.tsx";
import { Segmented } from "../../forms/index.ts";
import { ExtensionCatalog, PluginStages, pluginItem, pluginsOf, ServiceDesk, type LayerNow, type PluginEntry, type ServiceChange, type ServiceFinding, type ServiceStand } from "../index.ts";
import "./demo.css";

/* 六份写好的读数，按先后放。字段和道衍 VIEWS 里 extensions 那一行一样。 */

const garden = "act.garden@1", prune = "act.prune@1", closed = "session.closed@1";
const opened = Date.now() - 6 * 60_000, look = (n: number) => opened + n * 45_000;

interface Reading { note: string; plugins: PluginEntry[]; changes?: ServiceChange[]; findings?: ServiceFinding[] }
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

const warden = { plugin: "温室管家", layer: "services/warden" }, near = { plugin: "近岸模型", layer: "drivers/near" };
const untaken: ServiceFinding = { id: "untaken", what: "untaken", target: warden, kinds: [prune] };

const readings: Reading[] = [
  { note: "刚打开设置，还没有读数。启用了几个看得到，在不在工作还说不出。", plugins: list({}) },
  { note: "有了第一份读数。温室管家没有界面，照样说得清它站在哪里。", plugins: list({ warden: { attached: true, stands: [gate(0), bed(0)], untaken: [prune] }, journal: facts(0), near: works(0) }), findings: [untaken], changes: [{ id: "c1", at: look(1), what: "watched" }] },
  { note: "拦截手上一件，后面又来两件。点“定位”看是谁拿着。", plugins: list({ warden: { attached: true, stands: [gate(1, 1, 2, look(2)), bed(0)], untaken: [prune] }, journal: facts(0), near: works(1) }), findings: [untaken, { id: "waiting", what: "waiting", target: { ...warden, stand: `intercepts:${garden}` }, waiting: 2, inHand: 1, does: "intercepts", kinds: [garden] }],
    changes: [{ id: "c2", at: look(2), what: "moved", target: { ...warden, stand: `intercepts:${garden}` }, does: "intercepts", kinds: [garden], had: 1, inHand: [0, 1], waiting: [0, 2], looks: 1 }, { id: "c3", at: look(2), what: "turns", target: near, from: 0, to: 1 }] },
  { note: "拦截办完手上那件就撤下了，在等的两件直接往下送。接收共收到三件。", plugins: list({ warden: { attached: true, stands: [bed(3, look(3))], untaken: [prune] }, journal: facts(1, look(3)), says: "已记下 25 条。", near: works(0) }), findings: [untaken],
    changes: [{ id: "c4", at: look(3), what: "left", target: { ...warden, stand: `intercepts:${garden}` }, does: "intercepts", kinds: [garden] }, { id: "c5", at: look(3), what: "moved", target: { ...warden, stand: `takes:${garden}` }, does: "takes", kinds: [garden], had: 3, inHand: [0, 0], waiting: [0, 0], looks: 1 }] },
  { note: "插件仍是启用的，服务的连接却没有了。", plugins: list({ warden: { attached: false, stands: [], untaken: [garden, prune] }, journal: facts(1, look(3)), says: "已记下 25 条。", near: works(0) }), findings: [{ id: "gone", what: "gone", target: warden }], changes: [{ id: "c6", at: look(4), what: "detached", target: warden }] },
  { note: "重新启动之后件数从头算，换上的新版本也生效了。", plugins: list({
    warden: { attached: true, stands: [gate(0), bed(0), { ...bed(0), kinds: [prune] }], untaken: [] }, journal: facts(0), says: "已记下 25 条。", near: works(0),
    scribe: [{ name: "口述转写", version: "1.2", state: "running", layers: [{ contract: "formats" }, { contract: "displays", name: "scribe" }] }],
  }), changes: [{ id: "c7", at: look(5), what: "recounted" }, { id: "c8", at: look(5), what: "attached", target: warden }] },
];

function Playing({ onRestart }: { onRestart: () => void }) {
  const [at, go] = useState(0), [look_, setLook] = useState<"desk" | "cards">("desk");
  const { note, plugins, findings } = readings[at]!, last = at === readings.length - 1;
  const [from, mark] = useState(0), start = at === 0 ? 0 : last ? at : Math.max(1, from), log = { changes: readings.slice(0, at + 1).flatMap((one) => one.changes ?? []), since: look(start), baseline: readings[start]!.plugins, mark: () => mark(at) };
  const cards = useMemo(() => pluginsOf(plugins).map((plugin) => ({ plugin, item: pluginItem(plugin) })), [plugins]);
  return <>
    <div className="du-preferences-demo-readings">
      <Badge tone="warning">写好的读数</Badge>
      <Button size="sm" icon={last ? "refresh" : "chevronRight"} onClick={() => (last ? onRestart() : go(at + 1))}>{last ? "从头来" : "下一份读数"}</Button>
      <Segmented size="sm" aria-label="看法" value={look_} onChange={setLook} options={[{ value: "desk", label: "检查台" }, { value: "cards", label: "扩展卡" }]} />
      <Text size="sm" tone="subtle" role="status">{at + 1}/{readings.length} · {note}</Text>
    </div>
    {look_ === "desk" ? <ServiceDesk plugins={plugins} log={log} findings={findings} defaultTarget={{ plugin: "温室管家" }} />
      : <ExtensionCatalog items={cards.map(({ item }) => item)} onAction={() => undefined} details={({ id }) => <PluginStages plugin={cards.find(({ item }) => item.id === id)!.plugin} />} />}
  </>;
}

export function ServicesExample() {
  const [round, restart] = useState(0);
  return <Playing key={round} onRestart={() => restart(round + 1)} />;
}
