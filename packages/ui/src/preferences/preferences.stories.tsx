import { Switch } from "../forms/choice/Choice.tsx";
import { NativeSelect, RangeInput } from "../foundation/Input.tsx";
import type { Meta } from "@storybook/react-vite";
import { useState, type ReactNode } from "react";
import { Button } from "../foundation/Button.tsx";
import { SettingsPageExample } from "./demo/SettingsPageExample.tsx";
import { ServicesExample } from "./demo/ServicesExample.tsx";
import { ExtensionReview, ExtensionVersions, CapabilityRules, ChangeBar, ExtensionCatalog, Preference, SettingsDirectory, type ExtensionItem, type Scope } from "./index.ts";

const scopes: Scope[] = [{ id: "user", name: "个人" }, { id: "studio", name: "北窗工作室" }, { id: "book", name: "海岸图鉴" }];
type Values = { font?: number; files?: boolean; tone?: string };
const initial: Values[] = [{ font: 16, files: false, tone: "跟随系统" }, { font: 18 }, {}];
const available = [
  { id: "ink", title: "批注手册", author: "编辑组", version: "1.4", kinds: ["技能", "工具"], description: "标出图注里缺少来源的数字，整理成待核清单。", entries: ["检查图注", "汇总批注"] },
  { id: "atlas", title: "地图册", author: "资料室", version: "2.0", kinds: ["连接器", "面板"], description: "在资料旁查看相应海岸线与地名。", entries: ["查找地点", "在侧栏打开地图"] },
  { id: "voice", title: "离线口述", author: "声音实验室", version: "1.1", kinds: ["驱动", "HAL", "面板"], description: "把田野笔记转成可检索的文字，预览波形和时间戳。", entries: ["本机转写", "音频输入", "波形面板"] },
];
type State = { installed?: boolean; enabled?: boolean; connected?: boolean; next?: string; error?: string; disabled?: string[] };

function ExtensionsExample() {
  const [state, change] = useState<Record<string, State>>({
    ink: { installed: true, enabled: true }, atlas: { installed: true, enabled: false },
    voice: { error: "上次安装未完成，本地模型尚未下载。" },
  });
  const update = (id: string, patch: State) => change(old => ({ ...old, [id]: { ...old[id], ...patch } }));
  const [last, report] = useState("示例事件只改变这里的状态。");
  function run(id: string, action: string) {
    report(id + " → " + action);
    switch (action) {
      case "activate": return update(id, { enabled: true });
      case "disable": return update(id, { enabled: false });
      case "link": return update(id, { connected: true });
      case "unlink": return update(id, { connected: false });
      case "install": case "update": return update(id, { next: action, error: undefined });
      case "cancel": return update(id, { next: undefined });
      case "finish": return update(id, { next: undefined, installed: true, enabled: true });
      case "remove": return update(id, { next: undefined, connected: false, enabled: false, installed: false });
    }
  }
  const items: ExtensionItem[] = available.map(({ entries, ...item }) => {
    const { installed, enabled, connected, disabled = [], next, error } = state[item.id];
    const connector = item.kinds.includes("连接器");
    return {
      ...item, installed, enabled, error,
      status: { tone: enabled ? "success" : "neutral", label: !installed ? "可安装" : enabled ? "已启用" : "已停用" },
      progress: next ? { label: next === "install" ? "安装中" : "更新中", fraction: .62 } : undefined,
      contributions: entries.map(entry => ({
        id: entry, title: entry, enabled: !disabled.includes(entry),
        onChange: enabled ? checked => update(item.id, { disabled: checked ? disabled.filter(x => x !== entry) : [...disabled, entry] }) : undefined,
      })),
      actions: next ? [{ id: "cancel", label: "取消" }, { id: "finish", label: "模拟完成", primary: true }]
        : !installed ? [{ id: "install", label: error ? "重试安装" : "安装", primary: true }] : [
          { id: "remove", label: "移除" },
          { id: "update", label: "更新" },
          ...(connector ? [{ id: connected ? "unlink" : "link", label: connected ? "断开" : "连接" }] : []),
          { id: enabled ? "disable" : "activate", label: enabled ? "停用" : "启用", primary: !enabled },
        ],
    };
  });
  return <>
    <ExtensionCatalog items={items} onAction={run} />
    <p className="du-preferences-sub" role="status">{last}</p>
  </>;
}

function InstallExample() {
  const [opened, open] = useState(false);
  const [phase, change] = useState<"available" | "next" | "active">("available");
  const [choices, edit] = useState<Record<string, string | undefined>>({});
  const [scope, select] = useState("book");
  const preview = phase === "available";
  const options = [{ value: "ask", label: "每次询问" }, { value: "accept", label: "允许" }, { value: "reject", label: "拒绝" }];
  const packageInfo: ExtensionItem = {
    id: "tide", title: "潮汐观测台", author: "海岸研究组", version: "2.2", kinds: ["HAL", "驱动", "服务", "面板"],
    description: "读取观测设备并整理潮位，在阅读栏同步显示潮汐曲线。",
    contributions: [{ id: "record", title: "离线导入观测记录" }, { id: "plot", title: "潮位趋势图" }],
    actions: preview ? [{ id: "schedule", label: "安排更新", primary: true }] : [],
  };
  const state = phase === "next" ? "已安排，下次启动时切换。" : phase === "active" ? "更新已生效。" : "正在预览，当前运行版本保持不变。";
  return <>
    <Button size="sm" onClick={() => open(true)}>从文件夹添加</Button>
    {opened && <ExtensionReview source="示例文件夹 · 潮汐观测台" summary="本地示例，文件夹内容和启动结果均为模拟。"
      onClose={() => open(false)} programs={[{ id: "feed", name: "tide-reader", description: "读取观测设备" }]}
      candidates={[packageInfo]} onAction={(_, action) => { if (action === "schedule") change("next"); }}
      details={() => <ExtensionVersions current={phase === "active" ? "2.2" : "2.1"}
        next={preview ? "2.1" : "2.2"} description={state}
        actions={phase === "next" && <>
          <Button size="sm" variant="ghost" onClick={() => change("available")}>取消安排</Button>
          <Button size="sm" onClick={() => change("active")}>模拟重启</Button>
        </>} />} />}
    <h3>工具权限</h3>
    <div className="du-preferences-bar">
      <NativeSelect size="sm" aria-label="权限范围" value={scope} onChange={select}>
        {scopes.slice(1).map(layer => <option key={layer.id} value={layer.id}>{layer.name}</option>)}
      </NativeSelect>
    </div>
    <CapabilityRules<string> rules={["读取潮位", "生成报告"].map((name, index) => ({
      id: name, title: name, description: packageInfo.title, options, override: choices[scope + name],
      inherited: [{ ...scopes[0], value: index ? "ask" : "accept" },
        ...(scope === "book" && choices["studio" + name] != null ? [{ ...scopes[1], value: choices["studio" + name]! }] : [])],
    }))} onChange={(id, value) => edit(old => ({ ...old, [scope + id]: value }))} />
  </>;
}

function SettingsExample() {
  const [saved, save] = useState(initial);
  const [draft, edit] = useState(initial);
  const [active, select] = useState(1);
  const [notice, say] = useState("");
  const changeCount = draft.reduce((count, layer, i) => count +
    (["font", "tone", "files"] as const).filter(key => layer[key] !== saved[i][key]).length, 0);
  function setting<K extends keyof Values>(key: K, title: string, description: string, fallback: Required<Values>[K],
    editor: (value: Required<Values>[K], change: (value: Required<Values>[K]) => void, id: string, hint: string) => ReactNode) {
    const inherited = draft.slice(0, active).flatMap((layer, i) => {
      const value = layer[key];
      return value === undefined ? [] : [{ ...scopes[i], value: value as Required<Values>[K] }];
    });
    const override = draft[active][key] as Required<Values>[K] | undefined;
    const content = <Preference title={title} description={description} override={override}
      inherited={[{ id: "base", name: "默认", value: fallback }, ...inherited]}
      format={v => typeof v === "boolean" ? v ? "开" : "关" : String(v)}
      onChange={value => {
        say("");
        edit(layers => layers.map((layer, index) => index === active ? { ...layer, [key]: value } : layer));
      }}>{props => editor(props.value, props.onChange, props.id, props["aria-describedby"])}</Preference>;
    return { id: key, title, terms: description, modified: override !== undefined, content };
  }
  const reading = Object.assign({ font: 15, tone: "跟随系统" }, ...draft.slice(0, active + 1).map(layer =>
    Object.fromEntries(Object.entries(layer).filter(([, value]) => value !== undefined))));
  const paper = new Map([["暖纸", ["#fcf3df", "#492f22"]], ["月白", ["#edf4fc", "#23384d"]], ["墨色", ["#28272a", "#efede8"]]]);
  const [background, color] = paper.get(reading.tone) ?? ["var(--du-bg)", "var(--du-ink)"];
  return <>
    <h2>不同范围的设置</h2>
    <p>在个人、工作室与项目间切换，展开每一项查看值从哪里来。</p>
    <SettingsDirectory scopes={scopes} scope={scopes[active].id} onScopeChange={id => select(scopes.findIndex(s => s.id === id))}
      groups={[{ id: "reading", title: "阅读偏好", items: [
        setting("font", "正文字号", "预览当前范围使用的文字大小。", 15, (value, change, id, hint) =>
          <><RangeInput id={id} aria-describedby={hint} min={12} max={24} value={value} onChange={change} /> {value} px</>),
        setting("tone", "配色", "切换项目使用的外观偏好。", "跟随系统", (value, change, id, hint) =>
          <NativeSelect size="sm" id={id} aria-describedby={hint} value={value} onChange={change}>
            {["跟随系统", "暖纸", "月白", "墨色"].map(name => <option key={name}>{name}</option>)}
          </NativeSelect>),
        setting("files", "打开新成果", "完成后在阅读栏展示最新文件。", true, (value, change, id, hint) =>
          <Switch id={id} aria-describedby={hint} checked={value} onChange={change} />),
      ] }]} />
    <figure style={{ background, color, borderRadius: "var(--du-radius)", padding: "1em 1.5em", margin: "1em 0" }}>
      <figcaption>{scopes[active].name} · 阅读预览 · {reading.tone} · {reading.font} px</figcaption>
      <p style={{ fontSize: reading.font, lineHeight: 1.8, color }}>傍晚退潮后，浅滩上露出了几条银色的水道。我们在这里录下了海鸟归巢的声音。</p>
    </figure>
    {changeCount > 0 && <ChangeBar onUndo={() => edit(saved)} onSave={() => { save(draft); say("已应用到本地示例"); }}>
      {changeCount} 项待应用
    </ChangeBar>}
    <div role="status">{notice}</div>
  </>;
}

export default { title: "组织/设置与扩展", id: "preferences", decorators: [(Story) => <div className="du-preferences-demo"><Story /></div>] } satisfies Meta;

export const Scopes = { name: "不同范围的设置", render: () => <SettingsExample /> };
export const Extensions = { name: "扩展与连接", render: () => <><ExtensionsExample /><InstallExample /></> };
export const Services = { name: "插件带来的服务", render: () => <ServicesExample /> };
export const Page = { name: "整页设置", render: () => <SettingsPageExample /> };
