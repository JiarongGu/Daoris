import { useState } from "react";
import { Button } from "../core/foundation.ts";
import { ArtifactLibrary, StartPanel, TemplateDialog, TemplateGallery, type ArtifactTemplate, type ControlValues, type LibraryItem } from "../index.ts";
import { ago, helper, me } from "./content.ts";
import { newId, Situation, useLog, wait } from "./shell.tsx";
import { Thumb } from "./thumbs.tsx";

const item = (id: string, title: string, kind: LibraryItem["kind"], format: string, hours: number, from: string, extra: Partial<LibraryItem> = {}): LibraryItem =>
  ({ id, title, kind, format, updatedAt: ago(hours), from, thumbnail: <Thumb kind={kind} seed={id.charCodeAt(1) % 6} />, ...extra });

const firstItems: readonly LibraryItem[] = [
  item("a1", "周末徒步计划", "app", "HTML", 0.4, "周末去哪走走", { versions: 3, pinned: true, shared: true }),
  item("b2", "秋季读书会", "slides", "7 页", 5, "读书会", { versions: 6 }),
  item("c3", "行前说明", "document", "文稿", 2, "周末去哪走走"),
  item("d4", "海拔剖面", "diagram", "SVG", 1, "周末去哪走走", { versions: 2 }),
  item("e5", "搬家清单与预算", "sheet", "XLSX", 30, "搬家", { versions: 4 }),
  item("f6", "批量改照片名字", "code", "Python", 52, "整理照片"),
  item("a7", "阳台植物浇水提醒", "app", "HTML", 74, "阳台", { status: "generating" }),
  item("b8", "给房东的信", "document", "文稿", 98, "搬家", { shared: true }),
  item("c9", "旧书转让海报", "image", "PNG", 170, "整理书架", { status: "failed" }),
];
const older: readonly LibraryItem[] = [
  item("d10", "半年开销小结", "sheet", "CSV", 700, "记账"), item("e11", "家谱草图", "diagram", "SVG", 900, "家里的事"), item("f12", "面包配方换算", "app", "HTML", 1200, "厨房"),
];

const templates: readonly ArtifactTemplate[] = [
  {
    id: "invite", title: "活动邀请页", kind: "page", category: "生活", featured: true, about: "一页说清时间、地点和要带什么，可以直接发给朋友。", tags: ["聚会", "通知"], by: helper, thumbnail: <Thumb kind="page" seed={0} />,
    inputs: [
      { id: "name", type: "text", label: "活动名称", required: true, placeholder: "例如 秋天的饺子局", maxLength: 24 },
      { id: "place", type: "text", label: "地点", placeholder: "可以之后再定" },
      { id: "mood", type: "choice", label: "语气", options: [{ value: "轻松", label: "轻松" }, { value: "正式", label: "正式" }] },
      { id: "ink", type: "color", label: "主色", swatches: ["#b4583a", "#4f7a5b", "#5b7a8c", "#6f5b8c"] },
      { id: "reply", type: "switch", label: "让客人回复来不来", help: "需要保存数据，打开时会先问你。" },
    ],
    needs: ["保存回复"],
  },
  { id: "week", title: "一周安排", kind: "app", category: "生活", about: "拖动调整的七天日程，适合家里人一起看。", tags: ["日程"], by: helper, thumbnail: <Thumb kind="app" seed={1} />, needs: ["读取日历"] },
  { id: "report", title: "项目周报", kind: "document", category: "工作", featured: true, about: "进展、风险、下周三件事，写短一点。", tags: ["汇报"], by: helper, thumbnail: <Thumb kind="document" seed={2} />, inputs: [{ id: "name", type: "text", label: "项目名称", required: true }, { id: "length", type: "range", label: "篇幅", min: 200, max: 1200, step: 100, unit: " 字" }] },
  { id: "deck", title: "五页提案", kind: "slides", category: "工作", about: "问题、办法、代价、时间、要你做的决定。", by: helper, thumbnail: <Thumb kind="slides" seed={3} /> },
  { id: "budget", title: "预算表", kind: "sheet", category: "工作", about: "分项填数，自动算出合计和剩余。", by: helper, thumbnail: <Thumb kind="sheet" seed={4} /> },
  { id: "flow", title: "流程图", kind: "diagram", category: "学习", about: "把一段话里的步骤画成图。", by: helper, thumbnail: <Thumb kind="diagram" seed={5} /> },
  { id: "cards", title: "记忆卡片", kind: "app", category: "学习", about: "正反两面，记不住的多出现几次。", tags: ["背单词"], by: helper, thumbnail: <Thumb kind="app" seed={4} /> },
  { id: "ours", title: "读书会记录", kind: "document", category: "生活", own: true, about: "上次存下的样子：书名、摘抄、谁说了什么。", by: me, thumbnail: <Thumb kind="document" seed={0} /> },
];

type Mood = "ready" | "loading" | "problem" | "empty";
const moods = [{ value: "ready", label: "正常" }, { value: "loading", label: "正在取" }, { value: "problem", label: "没取来" }, { value: "empty", label: "还没有" }] as const;

export function LibraryScene() {
  const log = useLog();
  const [items, setItems] = useState(firstItems);
  const [more, setMore] = useState(true);
  const [mood, setMood] = useState<Mood>("ready");
  const [tab, setTab] = useState<"mine" | "templates">("mine");
  const [removed, setRemoved] = useState<{ gone: readonly LibraryItem[]; before: readonly LibraryItem[] }>();
  const [chosen, setChosen] = useState<ArtifactTemplate>();

  const create = (title: string, kind: LibraryItem["kind"], from: string) => {
    const id = newId("item");
    setMood("ready");
    setTab("mine");
    setItems((old) => [{ id, title, kind, from, status: "generating", updatedAt: Date.now() }, ...old]);
    void wait(2600).then(() => setItems((old) => old.map((entry) => (entry.id === id ? { ...entry, status: "ready", updatedAt: Date.now(), thumbnail: <Thumb kind={kind} seed={1} /> } : entry))));
  };
  const change = (id: string, next: Partial<LibraryItem>) => setItems((old) => old.map((entry) => (entry.id === id ? { ...entry, ...next } : entry)));

  return (
    <div className="du-artifacts-demo-stack">
      <StartPanel
        ideas={[
          { id: "page", label: "小应用", about: "能点能算的一页", icon: "puzzle" }, { id: "document", label: "文档", about: "说明、信、总结", icon: "fileText" }, { id: "slides", label: "幻灯片", about: "讲给别人听", icon: "columns" },
          { id: "diagram", label: "图示", about: "把关系画出来", icon: "chart" }, { id: "sheet", label: "表格", about: "算账和对比", icon: "table" },
        ]}
        kinds={[{ value: "auto", label: "由助手定", icon: "sparkle" }, { value: "document", label: "文档", icon: "fileText" }, { value: "app", label: "应用", icon: "puzzle" }, { value: "slides", label: "幻灯片", icon: "columns" }]}
        onPick={(idea) => { log("onPick", idea.label); setTab("templates"); }}
        onSubmit={async (text, kind) => { log("onSubmit", `${text}，${kind}`); await wait(300); create(text.length > 18 ? `${text.slice(0, 18)}…` : text, kind === "auto" ? "page" : kind, "刚才的请求"); }} />

      <div className="du-artifacts-demo-switch">
        <div role="group" aria-label="看哪一边">
          <Button variant={tab === "mine" ? "soft" : "ghost"} aria-pressed={tab === "mine"} icon="archive" onClick={() => setTab("mine")}>我的产物</Button>
          <Button variant={tab === "templates" ? "soft" : "ghost"} aria-pressed={tab === "templates"} icon="grid" onClick={() => setTab("templates")}>模板</Button>
        </div>
        <Situation label="情形" value={mood} options={moods} onChange={setMood} />
      </div>
      {removed && tab === "mine" && (
        <div role="status" className="du-artifacts-demo-undo">
          <span>删掉了{removed.gone.length === 1 ? `“${removed.gone[0]?.title}”` : `${removed.gone.length} 个产物`}</span>
          <Button size="sm" variant="ghost" icon="undo" onClick={() => { setItems(removed.before); setRemoved(undefined); }}>撤销</Button>
          <Button size="sm" variant="ghost" onClick={() => setRemoved(undefined)}>知道了</Button>
        </div>
      )}

      {tab === "mine" ? (
        <ArtifactLibrary items={mood === "ready" ? items : []} loading={mood === "loading"} problem={mood === "problem" ? "连不上存放产物的地方。" : undefined}
          onRetry={async () => { log("onRetry"); await wait(700); setMood("ready"); }}
          onOpen={(entry) => log("onOpen", entry.title)} onCreate={() => { log("onCreate"); setTab("templates"); setMood("ready"); }}
          onRename={async (entry, title) => { log("onRename", title); await wait(300); if (items.some((other) => other.id !== entry.id && other.title === title)) throw new Error("已经有一个同名的产物了"); change(entry.id, { title }); }}
          onPin={(entry, pinned) => { log("onPin", `${entry.title}：${pinned ? "收藏" : "取消"}`); change(entry.id, { pinned }); }}
          onDelete={async (gone) => { log("onDelete", gone.map((entry) => entry.title).join("、")); await wait(250); const ids = new Set(gone.map((entry) => entry.id)); setRemoved({ gone, before: items }); setItems(items.filter((entry) => !ids.has(entry.id))); }}
          bulkActions={(picked, clear) => <Button size="sm" variant="ghost" icon="download" onClick={() => { log("bulkActions", `导出 ${picked.length} 个`); clear(); }}>一起导出</Button>}
          menuFor={(entry) => [
            { id: "chat", label: "回到那段对话", icon: "chat", description: entry.from, onSelect: () => log("menuFor", `回到“${entry.from}”`) },
            { id: "template", label: "存成模板", icon: "copy", disabledReason: entry.status === "ready" || !entry.status ? undefined : "做好之后才能存成模板", onSelect: () => log("menuFor", `存成模板：${entry.title}`) },
          ]}
          onLoadMore={more && mood === "ready" ? async () => { log("onLoadMore"); await wait(700); setItems((old) => [...old, ...older]); setMore(false); } : undefined} />
      ) : (
        <TemplateGallery templates={mood === "ready" ? templates : []} loading={mood === "loading"} problem={mood === "problem" ? "模板没有取来。" : undefined} onRetry={() => { log("onRetry"); setMood("ready"); }}
          onPreview={(template) => { log("onPreview", template.title); setChosen(template); }} onUse={(template) => { log("onUse", template.title); if (template.inputs) setChosen(template); else create(template.title, template.kind, "模板"); }}
          onBlank={() => { log("onBlank"); document.querySelector<HTMLTextAreaElement>(".du-artifacts-demo-stack textarea")?.focus(); }} />
      )}

      <TemplateDialog template={chosen} onClose={() => setChosen(undefined)} renderPreview={(template, values) => <TemplateLook template={template} values={values} />}
        onUse={async (template, values) => { log("onUse", `${template.title} ${JSON.stringify(values)}`); await wait(400); create(String(values.name || template.title), template.kind, "模板"); setChosen(undefined); }}
        onDiscuss={(template) => { log("onDiscuss", template.title); setChosen(undefined); }} />
    </div>
  );
}

/** 模板的样子跟着填的内容变。 */
function TemplateLook({ template, values }: { template: ArtifactTemplate; values: ControlValues }) {
  if (template.id !== "invite") return <Thumb kind={template.kind} seed={template.id.length % 6} />;
  const ink = String(values.ink || "#b4583a");
  const formal = values.mood === "正式";
  return (
    <div className="du-artifacts-demo-invite" style={{ color: ink }}>
      <small>{formal ? "诚邀出席" : "来玩呀"}</small>
      <h1>{String(values.name || "活动名称")}</h1>
      <p>{formal ? "谨定于本周六下午三时" : "这周六下午三点，早来早吃"}</p>
      <p>{String(values.place || "地点待定")}</p>
      {values.reply === true && <span style={{ background: ink }}>{formal ? "确认出席" : "我要来"}</span>}
    </div>
  );
}
