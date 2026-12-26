import { ActBar, OutputsProvider, ReplyOutputs, ShelfRows, type OutputItem, type ShelfItem } from "../index.ts";

const base = { session: "reply", turn: "one", state: "done" as const, startedAt: Date.now() - 9 * 60_000, endedAt: Date.now() - 60_000 };
const items: OutputItem[] = [
  { ...base, id: "poster", kind: "document", title: "海报说明.md", note: "1 页", content: { type: "markdown", text: "# 春季市集\n\n四月第二个周末。" } },
  { ...base, id: "sheet", kind: "sheet", title: "摊位表.csv", note: "24 行", content: { type: "table", columns: [{ key: "name", title: "摊主" }], rows: [{ name: "周宁" }] } },
  { ...base, id: "edit", kind: "change", title: "改了两处", changes: [{ path: "页面/index.html", added: 12, removed: 3 }, { path: "页面/样式.css", added: 4, removed: 0 }] },
  { ...base, id: "check", kind: "command", title: "核对一遍", state: "failed", error: "有一行没有电话" },
];
const rows: ShelfItem[] = ["场地图.pdf", "报价单.xlsx", "致谢名单.md"].map((name, at) => ({ id: name, name, place: "春季市集", at: Date.now() - (at + 1) * 3_600_000, onOpen: () => {}, actions: [{ id: "copy", label: "复制路径", icon: "copy", pinned: true, run: () => "已复制" }, { id: "open", label: "用别的程序打开", icon: "external", run: () => {} }] }));

/** 回答下面交出的东西，和单独一列能打开的文件。 */
export function Reply() {
  return (
    <OutputsProvider session="reply" items={items} turns={[{ id: "one", session: "reply", ask: "把春季市集的材料备齐" }]}>
      <div style={{ display: "grid", gap: "var(--du-space-8)", maxWidth: 640, padding: "var(--du-space-6)" }}>
        <ReplyOutputs turn="one" />
        <ShelfRows items={rows} most={2} />
        <ActBar label="这一份" actions={[{ id: "keep", label: "留着", icon: "bookmark", pinned: true, pressed: true, run: () => {} }, { id: "again", label: "再做一次", icon: "refresh", pinned: true, run: () => {} }, { id: "drop", label: "不要了", icon: "trash", run: () => {} }]} />
      </div>
    </OutputsProvider>
  );
}
