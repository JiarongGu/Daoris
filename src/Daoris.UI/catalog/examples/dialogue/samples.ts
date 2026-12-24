/* 示例用的人、模型和文字。都是编的，换成宿主给的数据即可。 */
import type { Participant } from "../../../src/conversation/index.ts";
import type { EffortOption, ModelOption, PromptAttachment, RunChoice } from "../../../src/prompt/index.ts";

export const me: Participant = { id: "me", name: "你", kind: "person" };
export const helper: Participant = { id: "helper", name: "助手", kind: "agent" };

export const models: ModelOption[] = [
  { id: "swift", name: "轻快", detail: "短问答和改写，回得最快", efforts: ["low", "medium"] },
  { id: "steady", name: "均衡", detail: "日常写作和整理", efforts: ["low", "medium", "high"], accepts: ["image", "file"] },
  { id: "deep", name: "深思", detail: "材料多、要反复推敲的工作", efforts: ["low", "medium", "high"], accepts: ["image", "file"] },
];
export const efforts: EffortOption[] = [{ id: "low", name: "低" }, { id: "medium", name: "中" }, { id: "high", name: "高" }];

/** 选了什么，写成一句。 */
export const runName = ({ model, effort }: RunChoice) =>
  [models.find(({ id }) => id === model)?.name ?? model, efforts.find(({ id }) => id === effort)?.name].filter(Boolean).join(" · ");

export const material: PromptAttachment = { id: "material", name: "场地记录.txt", kind: "document", detail: "示例材料", lines: 5 };
export const materialText = `1 月 9 日周六下午，中心花园凉亭可以用，14:00 到 17:00。
去年有人一次带来六十本，桌子放不下，今年每人限十本。
教材没人换，最后都剩下了。
布置和收摊各缺两个人。
下雨可以借一楼活动室。`;

export const lastYear = { path: "社区活动/去年通知.md", text: "各位邻居：\n\n今年的旧书交换定在周日上午……" };

export const paperTitle = "旧书交换邀请";
export const paperPath = `${paperTitle}.md`;

/** greeting 为真时沿用去年的称呼，允许读旧通知才有。 */
export const letter = (greeting: boolean) => `# 旧书交换日

${greeting ? "各位邻居：\n\n" : ""}周六下午，中心花园有一场旧书交换。带一本读完的书来，换一本想读的回去。

## 时间和地点

1 月 9 日，周六，14:00 到 17:00，中心花园凉亭。

## 怎么换

- 每人最多带十本，到门口登记，领同样数量的换书券。
- 一张券换一本书，当天用完。
- 教材、缺页和受潮的书请留在家里。

## 想帮忙

布置和收摊各缺两个人。愿意来的话，在楼栋群里说一声。
`;
export const helpHeading = "## 想帮忙";
export const rain = "## 遇到下雨\n\n改到一楼活动室，时间不变。当天上午十点在楼栋群里通知。";
