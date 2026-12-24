// 示例里的人、素材和原话。人物、访谈与厂家都是虚构的，不对应任何真实产品。
import type { Attachment, HandoffCandidate, Participant } from "../../../src/conversation/index.ts";
import type { Person } from "../../../src/workspace/index.ts";

export const me: Participant = { id: "me", name: "你", kind: "person", role: "策展人" };
export const lead: Participant = { id: "lead", name: "纸镇", role: "统筹", maker: "甲厂", tone: 1 };
export const ear: Participant = { id: "ear", name: "回声", role: "听访谈", maker: "乙厂", tone: 2 };
export const pen: Participant = { id: "pen", name: "渡口", role: "写展签", maker: "丙厂", tone: 3 };
const twin: Participant = { id: "twin", name: "砂纸", role: "文字", maker: "丙厂", tone: 4 };
const gauge: Participant = { id: "gauge", name: "量尺", role: "核对", maker: "丁厂", tone: 5 };
const sight: Participant = { id: "sight", name: "准星", role: "核对", maker: "甲厂", tone: 6 };

export const crew = [lead, ear, pen, twin, gauge, sight];
export const whoIs = (id: string): Participant => crew.find((one) => one.id === id) ?? me;
/** 同一个人在 workspace 组件里的样子。 */
export const asPerson = ({ id, name, role, kind }: Participant): Person => ({ id, name, role, kind: kind === "person" ? "human" : "agent" });

/** 回声停下时，谁能接。 */
export const candidates: HandoffCandidate[] = [
  { participant: pen, suits: "接着就要写展签，正好读熟原话" },
  { participant: gauge, suits: "逐字核对最稳。选它接手，复核会自动换成别人" },
  { participant: twin, suits: "和渡口同一家，文字习惯相近" },
  { participant: sight, availability: "busy", detail: "手上还有一件", suits: "核对过两次口述展" },
  { participant: lead, availability: "busy", detail: "正在统筹" },
  { participant: ear, availability: "full", detail: "额度 14:00 恢复" },
];

export const intent = "用这三段访谈做一个小展，三月底开。不要做成怀旧展，让人看到他们今天还在修东西。";

export const materials: Attachment[] = [
  { id: "a1", name: "访谈一 陈桂生 修表.m4a", size: 38_400_000 },
  { id: "a2", name: "访谈二 吴秀兰 修伞.m4a", size: 29_100_000 },
  { id: "a3", name: "访谈三 何立冬 修收音机.m4a", size: 33_700_000 },
  { id: "a4", name: "社区展厅平面图.pdf", size: 820_000 },
];

/** 录音里的原话。展签上的每句引文都要能对回这里。 */
export interface Line { id: string; source: string; text: string; /** 转述而不是引用时，正文里的说法。 */ cited?: string }
export const lines: Line[] = [
  { id: "open", source: "访谈一 04:12", text: "铺子是八六年开的，那年我二十三。", cited: "据陈师傅自述" },
  { id: "watch", source: "访谈一 21:05", text: "表停了不算坏，没人肯打开看才算坏。" },
  { id: "umbrella", source: "访谈二 12:40", text: "伞骨断一根，我就换一根，不劝人买新的。" },
  { id: "debt", source: "访谈二 18:20", text: "那两年欠着钱，白天修伞，晚上也修伞。" },
  { id: "moved", source: "访谈三 02:30", text: "我八八年搬来，隔壁表铺刚开张。" },
  { id: "radio", source: "访谈三 06:10", text: "先听杂音，杂音会告诉你哪里松了。" },
];

export const titles = ["《还能修》", "《慢下来的街》"] as const;
/** 展名来回改的四次。改的人和改成的样子轮流出现。 */
export const quarrel = [
  "展名用《还能修》。短，说的是今天。",
  "《慢下来的街》更有画面，先改成这个。",
  "画面有了，但听着像在怀念从前。改回《还能修》。",
  "《还能修》像维修店的招牌，我还是改成《慢下来的街》。",
];
