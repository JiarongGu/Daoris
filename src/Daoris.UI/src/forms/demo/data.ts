import type { ConditionField, Doc, Option, TreeNode } from "../index.ts";
import { fromMarkdown } from "../index.ts";

export const pause = (time: number, signal?: AbortSignal) => new Promise<void>((resolve, reject) => {
  const timer = setTimeout(resolve, time);
  signal?.addEventListener("abort", () => {
    clearTimeout(timer);
    reject(new DOMException("aborted", "AbortError"));
  }, { once: true });
});

export const people: Option<string>[] = [
  { value: "lin", label: "林知夏", description: "产品，常驻上海", keywords: ["lzx"] },
  { value: "zhou", label: "周行远", description: "桌面端开发" },
  { value: "chen", label: "陈默", description: "测试与发布" },
  { value: "shen", label: "沈砚", description: "视觉设计" },
  { value: "gu", label: "顾南风", description: "数据与评测" },
  { value: "xu", label: "许清和", description: "文档" },
  { value: "he", label: "何以安", description: "休假到周五", disabled: "休假中，周五回来" },
  { value: "single", label: "单于明", description: "复姓，读作 chán yú", keywords: ["cym", "chanyu"] },
];

export const models: Option<string>[] = [
  { value: "deep", label: "深思", description: "复杂任务，慢一些", group: "常用", end: "约 2 分钟" },
  { value: "swift", label: "迅捷", description: "日常问答与改写", group: "常用", end: "几秒" },
  { value: "code", label: "工匠", description: "长时间写代码", group: "常用" },
  { value: "local-s", label: "本机小模型", description: "不联网", group: "本机" },
  { value: "local-l", label: "本机大模型", group: "本机", disabled: "需要 24 GB 显存，这台电脑有 12 GB" },
];

export const cities: Option<string>[] = ["北京", "上海", "广州", "深圳", "杭州", "南京", "苏州", "成都", "重庆", "武汉", "西安", "长沙", "天津", "青岛", "厦门", "昆明", "哈尔滨", "乌鲁木齐", "呼和浩特", "香港", "澳门", "台北"]
  .map((label) => ({ value: label, label, keywords: label === "重庆" ? ["cq", "chongqing"] : undefined }));

export const files: Option<string>[] = [
  "src/app/main.tsx", "src/app/routes.ts", "src/kernel/lease.ts", "src/kernel/record.ts", "docs/purpose.md", "docs/rebuild/20-forms.md", "tools/check.ts", "package.json", "README.md",
].map((path) => ({ value: path, label: path.split("/").pop()!, description: path }));

export const branches: Option<string>[] = ["main", "develop", "feature/forms", "feature/composer", "fix/ime-caret", "release/1.4"].map((label) => ({ value: label, label }));

export const thousands: Option<string>[] = Array.from({ length: 6000 }, (_, at) => ({
  value: `r${at}`, label: `记录 ${String(at + 1).padStart(4, "0")}`, group: `第 ${Math.floor(at / 1000) + 1} 批`,
}));

export const regions: TreeNode[] = [
  { value: "east", label: "华东", children: [
    { value: "sh", label: "上海", children: [{ value: "pudong", label: "浦东新区" }, { value: "xuhui", label: "徐汇区" }, { value: "jingan", label: "静安区" }] },
    { value: "zj", label: "浙江", children: [{ value: "hz", label: "杭州", children: [{ value: "xihu", label: "西湖区" }, { value: "binjiang", label: "滨江区" }] }, { value: "nb", label: "宁波" }] },
  ] },
  { value: "south", label: "华南", children: [
    { value: "gd", label: "广东", children: [{ value: "gz", label: "广州" }, { value: "sz", label: "深圳" }, { value: "zh", label: "珠海", disabled: true }] },
    { value: "hn", label: "海南", children: [{ value: "hk", label: "海口" }, { value: "sy", label: "三亚" }] },
  ] },
  { value: "north", label: "华北", children: [{ value: "bj", label: "北京" }, { value: "tj", label: "天津" }] },
];

export const folders: TreeNode[] = [
  { value: "src", label: "src", children: [
    { value: "src/forms", label: "forms", children: [{ value: "src/forms/index.ts", label: "index.ts" }, { value: "src/forms/Demo.tsx", label: "Demo.tsx" }] },
    { value: "src/files", label: "files", children: [{ value: "src/files/index.ts", label: "index.ts" }] },
    { value: "src/main.ts", label: "main.ts" },
  ] },
  { value: "docs", label: "docs", children: [{ value: "docs/purpose.md", label: "purpose.md" }, { value: "docs/plan.md", label: "plan.md" }] },
  { value: "vendor", label: "vendor", description: "展开时才读取", lazy: true },
  { value: "locked", label: "归档", description: "第一次读取会失败，可以重试", lazy: true },
];

export const conditionFields: ConditionField[] = [
  { value: "title", label: "标题", type: "text" },
  { value: "owner", label: "负责人", type: "choices", options: people },
  { value: "state", label: "状态", type: "choice", options: [{ value: "open", label: "进行中" }, { value: "wait", label: "等我处理" }, { value: "done", label: "已完成" }] },
  { value: "hours", label: "用时（小时）", type: "number" },
  { value: "pinned", label: "已置顶", type: "yes" },
];

export const sample: Doc = fromMarkdown(`## 本周要交付的

把[表单规范](https://example.com/forms)里剩下的三项做完，由 [@林知夏](mention:person/lin) 确认。

- [x] 校验时机：离开时查，出错后边改边查
- [ ] 中文输入法下的光标
- [ ] 长列表不卡

> 先放过，再及时。没填完的不催。

\`\`\`ts
const form = useForm({ initial, rules });
\`\`\`

改动说明写在 \`CHANGELOG.md\`，**不要**直接推送。`);

/** 画一张演示用的图片，不依赖任何素材文件 */
export async function makePicture(name = "窗外.png", hue = 18): Promise<File> {
  const canvas = document.createElement("canvas");
  canvas.width = 1200;
  canvas.height = 800;
  const pen = canvas.getContext("2d")!;
  const sky = pen.createLinearGradient(0, 0, 0, 800);
  sky.addColorStop(0, `hsl(${hue + 20} 42% 86%)`);
  sky.addColorStop(1, `hsl(${hue} 48% 70%)`);
  pen.fillStyle = sky;
  pen.fillRect(0, 0, 1200, 800);
  pen.fillStyle = `hsl(${hue + 12} 80% 95%)`;
  pen.beginPath();
  pen.arc(860, 240, 84, 0, 7);
  pen.fill();
  [[0, 560, 34], [180, 620, 27], [420, 690, 20]].forEach(([shift, base, light], at) => {
    pen.fillStyle = `hsl(${hue - at * 5} ${26 + at * 6}% ${light}%)`;
    pen.beginPath();
    pen.moveTo(0, 800);
    for (let x = 0; x <= 1200; x += 20) pen.lineTo(x, base! - Math.sin((x + shift!) / 170) * 74 - Math.sin((x + shift!) / 61) * 20);
    pen.lineTo(1200, 800);
    pen.fill();
  });
  const blob = await new Promise<Blob>((resolve) => canvas.toBlob((made) => resolve(made!), "image/png"));
  return new File([blob], name, { type: "image/png" });
}
