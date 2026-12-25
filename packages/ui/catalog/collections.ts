import declarations from "virtual:daoris-declarations";
import type { ComponentType } from "react";
import "../src/foundation/tokens.css";
import "../src/foundation/base.css";

const barrels = import.meta.glob<object>("../src/*/index.ts", { eager: true });

const demos = import.meta.glob<{ default: ComponentType }>("../src/*/Demo.tsx", { eager: true });
const sources = import.meta.glob<string>(["../src/*/Demo.tsx", "../src/*/demo/**/*.{ts,tsx,css}", "../src/*/[Dd]emo*.{ts,tsx,css}"], { eager: true, query: "?raw", import: "default" });
function sourcesFor(files: Record<string, string>, path: string) {
  const entries = Object.entries(files).filter(([file]) => file.startsWith(path));
  return Object.fromEntries(entries.map(([file, text]) => [file.slice(path.length), text])) as Record<string, string>;
}
const notes = import.meta.glob<string>("../src/*/*.md", { eager: true, query: "?raw", import: "default" });

const examples = import.meta.glob<{ default: ComponentType }>("./examples/*/Demo.tsx", { eager: true });
const exampleFiles = import.meta.glob<string>("./examples/**/*.{ts,tsx,css}", { eager: true, query: "?raw", import: "default" });

export const compositions = [
  ["desk", "工作中的会话", "从团队交付的成果追到另一段对话里的原件，再回到正在读的回复。", "M3 4h18v16H3zM8 4v16M16 4v16M10 8h4m-4 4h3"],
  ["dialogue", "对话与产物", "从提问、查看工具请求到修改成稿和比较版本。", "M3 4h18v12H9l-6 5z M7 8h10 M7 12h6"],
  ["sessions", "会话与活动", "切到需要你答复的会话，再回到原来的草稿和阅读位置。", "M3 4h18v16H3z M9 4v16 M12 9h6m-6 5h4"],
  ["plugin", "插件与服务", "试一次注册、拦截和调度。关闭面板后，服务仍能接收观测。", "M8 3v6m8-6v6M5 9h14v2a7 7 0 0 1-14 0ZM12 18v4"],
  ["handover", "转接与复核", "用一份访谈开始协作，把材料和已答事项一起交接。", "M3 8h17l-5-5m6 13H4l5 5"],
].map(([id, title, description, icon]) => {
  const path = "./examples/" + id + "/";
  return { id, group: "Examples", title, description, icon, api: [] as string[], manual: "",
    Demo: examples[path + "Demo.tsx"]?.default,
    sources: sourcesFor(exampleFiles, path), components: [] as string[],
  };
});

const families = [
  ["prompt","Prompt","输入与模型","提示词、模型与档位、上下文、命令、语音、排队与送达","M3 5h18v14H3z M7 9l3 3-3 3m6 0h4"],
  ["context","Context","项目与记忆","项目、指令、知识、记忆、修订、压缩与研究引用","M12 6c-4-3-7-2-10-1v14c3-1 6-2 10 1 4-3 7-2 10-1V5c-3-1-6-2-10 1zm0 0v14"],
  ["artifacts","Artifacts","产物与预览","产物、模板、网页、版本、选区批注、修订、演示与导出","M3 4h18v14H3zM7 21h10M12 18v3M3 8h18m-5 0v10"],
  ["outputs","Outputs","输出与交付","工具输出、后台任务、实时追踪、成果预览、回到来源","M3 4h18v16H3z M6 9l3 3-3 3m6 0h5"],
  ["operations","Operations","运行与调度","后台任务、并行会话、资源、排期、转接、复核与恢复","M3 12h4l3-8 4 16 3-8h4 M4 4h2m12 16h2"],
  ["identity","Identity","账户与接入","多账号、组织、登录、配对、授权与连接状态","M4 21v-2a8 6 0 0 1 16 0v2 M16 7a4 4 0 1 1-8 0 4 4 0 1 1 8 0"],
  ["companion","Companion","桌面助手","快捷唤起、截取材料、选区改写、通知与返回来源","M3 4h18v14H3z M3 9h18 M8 18v3m8-3v3 M5 21h14"],
  ["displays","Displays","扩展面板","实时状态、显示插槽、交互分块、动态渲染与故障恢复","M3 3h18v18H3z M3 8h18 M10 8v13 M14 12h4m-4 4h3"],
  ["preferences","Preferences","设置与扩展","配置来源、覆盖、插件、技能、连接器、驱动、权限与更新","M3 6h5m4 0h9M3 12h10m4 0h4M3 18h3m4 0h11 M8 4h4v4H8z M13 10h4v4h-4zM6 16h4v4H6z"],
  ["foundation","Foundation","基础与反馈","设计变量、字体、按钮、图标、状态、提示、徽标与加载","M4 4h6v6H4z M14 4h6v6h-6z M4 14h6v6H4z M14 14h6v6h-6z"],
  ["forms","Forms","表单与输入","输入、校验、选项、撰写、附件、文本编辑","M3 5h18v14H3z M8 9h4m-2 0v6m-2 0h4m3-3h2"],
  ["navigation","Navigation","导航与浮层","工作区、列表、分栏、菜单、弹窗、命令与焦点","M3 4h18v16H3z M9 4v16 M6 8h.01M6 12h.01M13 8h4"],
  ["data","Data","表格与图表","数据、网格、排序、筛选、指标、趋势与钻取","M3 3v17h18 M7 15l5-7 4 4 5-7"],
  ["conversation","Conversation","对话与活动","消息、会话、工具、流式内容、协作、推理与交接","M5 4h14q2 0 2 2v9q0 2-2 2h-9l-5 4v-4q-2 0-2-2V6q0-2 2-2z M8 9h8 M8 13h5"],
  ["workspace","Workspace","协作与看板","成员、任务、分配、讨论、决定、审批与收件箱","M4 5h4v14H4z M10 5h4v8h-4z M16 5h4v11h-4z"],
  ["calendar","Calendar","日期与排期","日历、时区、日期范围、时刻、周期与日程","M4 5h16v16H4z M8 3v4m8-4v4M4 10h16 M8 14h2m4 0h2 M8 17h2"],
  ["files","Files","文件与传输","素材、网格、路径、选择、拖放、冲突与版本","M3 6q0-1 1-1h5l2 3h9q1 0 1 1v9q0 1-1 1H4q-1 0-1-1z M3 10h18"],
  ["documents","Documents","文档与批注","排版、Markdown、目录、选区、引用、注释与阅读","M5 3h9l5 5v13H5z M14 3v6h5M9 13h6m-6 4h5"],
  ["developer","Developer","代码与终端","代码、高亮、行号、差异对比、变更审阅与日志","M8 7l-5 5 5 5m8-10 5 5-5 5M14 4l-4 16"],
  ["media","Media","图像与影音","灯箱、相册、裁切、比较、音频、视频与字幕","M3 4h18v16H3z M3 17l5-5 3 3 4-5 6 7 M8 8h.1"],
  ["canvas","Canvas","画布与关系图","节点、连线、缩放、框选、拖动、撤销与思维导图","M3 3h6v6H3z M15 15h6v6h-6z M3 16h5v5H3z M9 6h5q4 0 4 4v5M6 9v7"],
] as const;

export const collections = families.map(([id, group, title, description, icon]) => {
  const path = "../src/" + id + "/";
  const example = path + "Demo.tsx";
  const api = Object.keys(barrels[path + "index.ts"] ?? {}).sort((a, b) => a.localeCompare(b, "en"));
  const components = api.filter(name => declarations[group]?.[name]?.component);
  const manual = Object.entries(notes).filter(([file]) => file.startsWith(path)).map(([, text]) => text).join("\n\n");
  return { id, group, title, description, icon, api, manual, Demo: demos[example]?.default, sources: sourcesFor(sources, path), components };
});
export type Collection = typeof collections[number];
export const entries = [...compositions, ...collections];

const indexed = collections.flatMap(item => item.api.map(name => {
  const symbol = declarations[item.group]?.[name];
  const description = symbol?.note || "";
  const text = [description, ...symbol?.fields.map(field => field.name + " " + field.note) ?? []].join(" ");
  return { item, name, key: name.toLowerCase(), description, text: text.toLowerCase() };
}));

export function searchCatalog(match: string) {
  if (!match) return { groups: collections, demos: compositions, results: [] };
  const rank = (symbol: typeof indexed[number]) => symbol.key === match ? 0 : symbol.key.startsWith(match) ? 1 :
    symbol.key.includes(match) ? 2 : 3;
  const results = indexed.filter(symbol => symbol.key.includes(match) || symbol.text.includes(match))
    .sort((left, right) => rank(left) - rank(right));
  const hits = new Set(results.map(result => result.item.id));
  const matches = (item: typeof entries[number]) => [item.title, item.group, item.description].join(" ").toLowerCase().includes(match);
  const groups = collections.filter(item => matches(item) || hits.has(item.id));
  return { groups, demos: compositions.filter(matches), results };
}
