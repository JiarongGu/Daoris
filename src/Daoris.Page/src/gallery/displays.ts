import type { DisplayBlock, Panel } from "../gen/views.ts";

/// What a plugin may put in a panel, one of each kind the window draws, as it comes over the wire. `Daoris.Views.Display.Show` writes the
/// same from C#. The last is of a kind no window knows, so it is told in its author's words.
const say = (everyone: string, chinese: string) => ({ "*": everyone, "zh-Hans": chinese });
const at = "2026-12-01T04:12:00Z";
const leaf = "data:image/svg+xml;utf8," + encodeURIComponent(
  '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 160 90"><rect width="160" height="90" fill="#dfe8d8"/><path d="M80 78C44 60 44 26 80 12c36 14 36 48 0 66Zm0 0V30" fill="#7fa36b" stroke="#48653a" stroke-width="3"/></svg>');

export const blocks: DisplayBlock[] = [
  { kind: "text", data: { text: "# March\nCheck the **greenhouse** before the [autumn notes](session/4).\n\n- [x] Sow the peas\n- [ ] Turn the compost\n\n> Frost is still likely." } },
  { kind: "actions", data: { links: [{ label: say("Open the notes", "打开笔记"), to: "session/4", main: true }, { label: "example.org", to: "https://example.org/" }] } },
  { kind: "stats", data: { stats: [
    { label: say("Sown", "已播种"), value: 24, tone: "good", trend: [3, 8, 7, 15, 24] },
    { label: say("Lost to frost", "冻损"), value: 2, tone: "bad", note: say("both on the north side", "都在北侧") },
    { label: say("Last watering", "上次浇水"), value: { kind: "duration", data: { seconds: 5400 } } },
  ] } },
  { kind: "columns", items: [
    { kind: "progress", data: { gauges: [
      { label: say("Beds dug", "已翻的苗床"), done: 5, of: 8 }, { label: say("Seed order", "种子订单"), note: say("The supplier has not said when", "供应商还没给出时间") },
      { label: say("Fence", "围栏"), done: 1, tone: "good" },
    ] } },
    { kind: "bars", data: { bars: [{ label: say("Peas", "豌豆"), value: 12, reads: "12 kg" }, { label: say("Beans", "豆角"), value: 7.5, reads: "7.5 kg", tone: "plain" }] } },
  ] },
  { kind: "tabs", data: { titles: [say("Plants", "植物"), say("Beds", "苗床"), say("Log", "记录")] }, items: [
    { kind: "table", data: {
      columns: [{ title: say("Plant", "植物") }, { title: say("Stands", "状态") }, { title: say("Sown", "播种") }, { title: say("Rows", "行数"), align: "end" }],
      rows: [
        { cells: ["Pea", { kind: "tag", data: { text: say("Up", "已出苗"), tone: "good" } }, { kind: "time", data: { at } }, 12], to: "session/4" },
        { cells: ["Bean", { kind: "tag", data: { text: say("Waiting", "等待"), tone: "warn" } }, { kind: "time", data: { at: "2026-11-20T09:00:00Z" } }, 3] },
      ],
    } },
    { kind: "tree", data: { nodes: [{ label: say("North", "北侧"), children: [
      { label: "N1", note: say("4 rows", "4 行"), tone: "good", to: "session/4" }, { label: "N2", tone: "bad", children: [] },
    ] }, { label: say("South", "南侧"), folded: true, children: [{ label: "S1" }] }] } },
    { kind: "timeline", data: { moments: [
      { at, title: say("Peas came up", "豌豆出苗"), text: say("Two days *early*.", "早了*两天*。"), tone: "good", to: "session/4" },
      { at: "2026-11-20T09:00:00Z", title: say("Beds dug", "翻好苗床") },
    ] } },
  ] },
  { kind: "figure", data: { image: leaf, alt: say("A pea leaf", "一片豌豆叶"), caption: say("Bed N1", "苗床 N1") }, items: [
    { kind: "fields", data: { fields: [{ label: say("Variety", "品种"), value: "Early Onward" }, { label: say("Spacing", "株距"), value: 7, note: "cm" }] } },
  ] },
  { kind: "list", data: { items: [{ title: say("Buy twine", "买麻绳"), text: say("For the bean poles", "给豆角架用"), aside: { kind: "time", data: { at } }, tone: "live" }] } },
  { kind: "notice", data: { tone: "warn", title: say("Frost tonight", "今晚有霜冻"), text: say("Cover beds `N1` and `N2`.", "请盖好 `N1` 和 `N2`。") } },
  { kind: "section", data: { title: say("Watering script", "浇水脚本"), folded: true }, items: [{ kind: "code", data: { text: "-valve open 10\n+valve open 12", language: "diff" } }] },
  { kind: "chart", data: { title: say("Watering", "浇水"), steps: [say("Mon", "周一"), say("Tue", "周二"), say("Wed", "周三"), say("Thu", "周四")],
    series: [{ label: say("Beds", "苗床"), values: [3, 5, null, 4] }], levels: [{ label: say("Planned", "计划"), value: 4 }] } },
  { kind: "trend", data: { title: say("Soil", "土壤湿度"), at: ["2026-11-30T09:00:00Z", "2026-11-30T21:00:00Z", at], series: [{ label: "N1", values: [41, 38, 44] }, { label: "N2", values: [36, null, 40] }] } },
  { kind: "share", data: { label: say("Beds sown", "已播苗床"), value: 0.75, note: say("9 of 12", "12 块中的 9 块") } },
  { kind: "diff", data: { file: "calendar.md", text: "@@ -1,3 +1,3 @@\n # Calendar\n-Sow the beans on the first.\n+Sow the beans on the ninth.\n Water daily." } },
  { kind: "log", data: { title: say("Sensor", "传感器"), text: "\u001b[32mok\u001b[0m N1\n\u001b[33mdry\u001b[0m N2\n\u001b[32mok\u001b[0m S1\n" } },
  { kind: "garden.weather-map", data: { zoom: 3 }, text: say("Rain is moving in from the west.", "雨正从西边过来。") },
];

export const journal: Panel = { title: say("Planting journal", "种植日志"), summary: say("Check the greenhouse", "检查温室"), tone: "good", target: "session/4", blocks };
