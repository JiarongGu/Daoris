// 四个插件，其中两个没有任何界面。每按一步，station.ts 给出新的读数和记录，检查台说清装上、启用、在工作各到哪里，刚才又变了什么。
import { useMemo, useReducer, useState } from "react";
import { TrendChart } from "../../../src/data/index.ts";
import { DisplayPanel } from "../../../src/displays/index.ts";
import { Badge, Button, Text, ToggleButton } from "../../../src/foundation/index.ts";
import { ServiceDesk, useServiceLog, type ExtensionAction, type PluginPair } from "../../../src/preferences/index.ts";
import { birdPlugin, create, levelAt, readingOf, step, tidePlugin, timeOf, type Station, type Step } from "./station.ts";
import "./plugin.css";

export default function Demo() {
  const [station, move] = useReducer((old: Station, { what, at }: { what: Step; at: number }) => step(old, what, at), undefined, () => create(Date.now()));
  const [looking, look] = useState(true), [panel, showPanel] = useState(true), [seenAt, seen] = useState(Date.now);
  const plugins = useMemo(() => readingOf(station, looking), [station, looking]), log = useServiceLog(plugins, { at: seenAt });
  // 示例里每做一步就取一次读数，读数和这一步的记录写同一个时刻。
  const run = (what: Step) => { const at = Date.now(); seen(at); move({ what, at }); };
  const { attached, running, enabled, busy, calibrating, repaired, listening, kept } = station;
  const away = !running ? `${tidePlugin}本次启动没有运行` : !attached ? "采集服务没有连接" : undefined;

  const actions = ({ name }: PluginPair): ExtensionAction[] => name === tidePlugin ? [{ id: "toggle", label: enabled ? "关闭" : "启用", hint: "下次启动生效" }]
    : name === birdPlugin && !listening ? [{ id: "repair", label: repaired ? "已补上，等下次启动" : "补上模型文件", primary: !repaired, disabled: repaired }] : [];

  return <div className="cat-plugin">
    <div className="cat-plugin-bar" role="group" aria-label="演示控制">
      <Badge tone="warning">模拟</Badge>
      <Button size="sm" variant="solid" icon="send" onClick={() => run("send")}>发送下一次观测</Button>
      <Button size="sm" icon="repeat" disabledReason={away} onClick={() => run("repeat")}>重发上一条</Button>
      <ToggleButton size="sm" pressed={busy} disabledReason={away} onPressedChange={() => run("busy")}>占住仪器</ToggleButton>
      <Button size="sm" disabledReason={away ?? (calibrating ? "已经登记了" : undefined)} onClick={() => run("calibrate")}>让服务登记校准</Button>
      <Button size="sm" disabledReason={away} onClick={() => run("drop")}>断开采集服务</Button>
      <Button size="sm" icon="refresh" onClick={() => run("restart")}>重启道衍</Button>
      <ToggleButton size="sm" variant="ghost" icon={looking ? "eye" : "eyeOff"} pressed={looking} onPressedChange={(on) => { seen(Date.now()); look(on); }}>{looking ? "正在取读数" : "没有取读数"}</ToggleButton>
    </div>
    <Text as="p" size="sm" tone="subtle" role="status" className="cat-plugin-tip">{looking ? station.tip : "没有人看的时候没有读数，插件照常运行。启用到哪一步仍然知道。"}</Text>
    <ServiceDesk plugins={plugins} log={log} events={station.events} defaultTarget={{ plugin: tidePlugin }} actions={actions}
      onAction={(_, action) => { if (action === "toggle" || action === "repair") run(action); }}
      layerActions={({ name, now }, { contract }) => name === tidePlugin && now && contract === "displays" && <Button size="xs" aria-expanded={panel} onClick={() => showPanel(!panel)}>{panel ? "收起面板" : "打开面板"}</Button>}
      details={({ name, now }) => name === tidePlugin && now && (panel ? <DisplayPanel look="card" level={4} display={{
        id: "tide-level", title: "沿海站潮位", summary: `${levelAt(kept.at(-1) ?? 1)} 米`, state: attached ? undefined : "stopped", source: { name: tidePlugin },
        content: <TrendChart label="每十分钟的潮位" x={kept.map(timeOf)} height={160} series={[{ key: "level", name: "潮位", values: kept.map(levelAt) }]} format={value => `${value.toFixed(2)} 米`} />,
      }} /> : <Text as="p" size="sm" tone="subtle">面板收起了，服务照常工作。接着发观测，再打开就能看到新的点。</Text>)} />
  </div>;
}
