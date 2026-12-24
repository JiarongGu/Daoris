/*
  这件事里的人、原话和数字，全是编的。
  占比、均摊、一年多少钱都从这里的几组数算出来，正文、表格和说明取同一份，不会各写各的。
*/
import type { Participant } from "../../../src/conversation/index.ts";

export const me: Participant = { id: "me", name: "你", kind: "person" };
export const writer: Participant = { id: "yan", name: "阿砚", role: "主笔", maker: "山海", model: "长卷", tone: 1 };
export const counter: Participant = { id: "heng", name: "小衡", role: "核对数据", maker: "云台", model: "三号", tone: 2 };
export const listener: Participant = { id: "lan", name: "听澜", role: "整理访谈", maker: "松间", model: "细读", tone: 4 };
export const teller: Participant = { id: "chou", name: "算筹", role: "测算费用", maker: "北汀", model: "精算", tone: 5 };

/* ---------- 客流：第 2 版补上了第六周东门缺的记录 ---------- */
export type FlowVersion = 1 | 2;
export interface Evening { day: string; early: number; late: number }

const days = ["周二", "周三", "周四", "周五", "周六"];
const evenings = (early: number[], late: number[]): Evening[] => days.map((day, at) => ({ day, early: early[at]!, late: late[at]! }));
const byVersion: Record<FlowVersion, Evening[]> = {
  1: evenings([62, 71, 68, 92, 112], [21, 24, 26, 55, 79]),
  2: evenings([62, 71, 68, 94, 118], [21, 24, 26, 57, 83]),
};
export const eveningsOf = (version: FlowVersion): Evening[] => byVersion[version];

export const weeks = Array.from({ length: 11 }, (_, at) => `第 ${at + 1} 周`);
const lateEnds = [58, 62, 66, 69, 71, 73, 72, 74, 73, 76, 76];
/** 九点后平均每晚在馆，一周一个点。第 1 版的第六周少了东门。 */
export const weeklyEnds = (version: FlowVersion): number[] => lateEnds.map((value, at) => version === 1 && at === 5 ? 40 : value);
export const weeklyRest = [20, 22, 23, 24, 23, 25, 24, 25, 24, 25, 26];

const sum = (values: readonly number[]) => values.reduce((all, one) => all + one, 0);
export function flowFacts(version: FlowVersion) {
  const late = eveningsOf(version).map(one => one.late), ends = late[3]! + late[4]!;
  return { average: sum(late) / 5, endsAverage: ends / 2, share: ends / sum(late), least: late[0]!, most: late[4]! };
}

/** 补录时一行一行记下的。 */
export const eastLog = [
  "周二  20–21 点  东门少记  4 人", "周二  21–22 点  东门少记  3 人", "周三  20–21 点  东门少记  5 人", "周三  21–22 点  东门少记  4 人", "周四  20–21 点  东门少记  3 人",
  "周四  21–22 点  东门少记  2 人", "周五  20–21 点  东门少记 22 人", "周五  21–22 点  东门少记 22 人", "周六  20–21 点  东门少记 66 人", "周六  21–22 点  东门少记 44 人",
];

/* ---------- 访谈 ---------- */
export interface Reader { id: string; who: string; nights: string; leaves: string; cares: string }
export const readers: Reader[] = [
  { id: "01", who: "研究生", nights: "周二、周四", leaves: "21:30", cares: "查资料" },
  { id: "02", who: "退休工程师", nights: "周三", leaves: "20:40", cares: "看报" },
  { id: "03", who: "两个孩子的家长", nights: "周六", leaves: "21:45", cares: "亲子共读" },
  { id: "04", who: "高三学生", nights: "周五、周六", leaves: "22:00", cares: "自习" },
  { id: "05", who: "自由译者", nights: "周二、周三", leaves: "21:50", cares: "安静" },
  { id: "06", who: "高三学生", nights: "周六", leaves: "22:00", cares: "自习" },
  { id: "07", who: "便利店店员", nights: "周五、周六", leaves: "22:00", cares: "备考会计" },
  { id: "08", who: "社区护士", nights: "周五", leaves: "21:40", cares: "借还书" },
  { id: "09", who: "大学老师", nights: "周四", leaves: "21:10", cares: "借还书" },
  { id: "10", who: "外卖骑手", nights: "周六", leaves: "21:55", cares: "歇脚、充电" },
  { id: "11", who: "住在城东的读者", nights: "周五", leaves: "21:35", cares: "赶末班车" },
  { id: "12", who: "一年级学生的家长", nights: "周六", leaves: "21:30", cares: "亲子共读" },
  { id: "13", who: "备考的上班族", nights: "周五、周六", leaves: "22:00", cares: "自习" },
  { id: "14", who: "摄影爱好者", nights: "周六", leaves: "21:20", cares: "看画册" },
];
export const endsReaders = readers.filter(({ nights }) => /周五|周六/u.test(nights)).length;

export interface Voice { id: string; when: string; text: string; about: string }
export const voices: Voice[] = [
  { id: "07", when: "周五 21:14，二楼自习区", text: "店里八点半才打烊，赶过来坐下差不多九点了。九点关门的话，我等于没有图书馆。", about: "试点期间来过 9 晚，都在周五和周六。" },
  { id: "03", when: "周六 20:52，儿童区", text: "周六晚上孩子肯来，是因为第二天不用上学。平时九点半就得睡，开着我们也来不了。", about: "另一位家长（读者 12）说的也是这个意思。" },
  { id: "05", when: "周三 21:20，三楼靠窗", text: "周二周三人少，安静，我反而专挑这两天。要是只能留两天，我猜留不到我头上。", about: "14 位里只有他们一位专挑平日晚上，但说得很明白。" },
  { id: "11", when: "周五 21:28，一楼大厅", text: "开到十点我很高兴，可 21 路末班车是十点零五，走到车站要八分钟。每次我都九点半就开始收东西。", about: "其余 13 位没有提到末班车，时刻表还没有人核对。" },
];
export const voiceOf = (id: string): Voice => voices.find(one => one.id === id)!;
export const readerName = (id: string): string => `读者 ${id} · ${readers.find(one => one.id === id)!.who}`;

/* ---------- 费用：一年按开馆 50 周算 ---------- */
export interface Way { id: string; label: string; detail: string; night: number }
export const ways: Way[] = [
  { id: "mixed", label: "一名馆员加一名外包保安", detail: "每晚 463 元。借还和应急都有人管，馆员的晚班少一半", night: 180 + 128 + 60 + 95 },
  { id: "staff", label: "两名馆员轮班", detail: "每晚 515 元。最熟悉馆藏，晚班要从白天的人里排", night: 180 * 2 + 60 + 95 },
  { id: "guard", label: "两名外包保安", detail: "每晚 411 元。九点以后只能自助借还", night: 128 * 2 + 60 + 95 },
];
export const wayOf = (id: string): Way => ways.find(one => one.id === id) ?? ways[0]!;
export const nights = { five: 250, two: 100 };
export function costOf(way: string, flow: FlowVersion) {
  const { night } = wayOf(way), { average, endsAverage } = flowFacts(flow);
  return { night, five: night * nights.five, two: night * nights.two, eachFive: night / average, eachTwo: night / endsAverage };
}

/* ---------- 写法 ---------- */
export const whole = (value: number): string => Math.round(value).toLocaleString("zh-CN");
export const tenth = (value: number): string => value.toFixed(1);
export const percent = (share: number): string => `${Math.round(share * 100)}%`;
