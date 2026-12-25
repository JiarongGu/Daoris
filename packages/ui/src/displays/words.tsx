import { defineWords } from "../foundation/words.tsx";
import type { DisplayActionName, DisplayState } from "./types.ts";

/** 这一组组件自己说的话。时间、重试、关闭这类公用的在 foundation 的词表里。 */
export interface DisplayWords {
  panels: string;
  states: Record<DisplayState, string>;
  actions: Record<DisplayActionName, string>;
  more: string;
  actionFailed: string;
  stoppedNote: string;
  trouble: string;
  waiting: string;
  nothing: string;
  hold: string;
  release: string;
  held: string;
  missed: (count: number) => string;
  from: string;
  open: string;
  withdrawn: (title: string) => string;
  unknown: (kind: string) => string;
  arriving: string;
  unread: (kind: string) => string;
  unreadKept: string;
  threw: string;
  panelThrew: (title: string) => string;
  unharmed: string;
  raw: (kind: string) => string;
  tooDeep: string;
  rest: (count: number) => string;
  yes: string;
  no: string;
}

const displayChinese: DisplayWords = {
  panels: "扩展面板",
  states: { live: "正在更新", idle: "暂无新内容", done: "已结束", stopped: "已停止更新", withdrawn: "已撤回" },
  actions: { refresh: "重新获取", stop: "停止更新", resume: "继续更新", dismiss: "移除" },
  more: "更多操作",
  actionFailed: "没能完成，请再试一次",
  stoppedNote: "下面是停止前的内容。",
  trouble: "更新时遇到问题",
  waiting: "正在等第一份内容",
  nothing: "现在没有要显示的内容",
  hold: "停在这一份慢慢看",
  release: "看最新",
  held: "停在这一份",
  missed: (count) => `之后又更新了 ${count} 次`,
  from: "来自",
  open: "打开相关内容",
  withdrawn: (title) => `${title}已撤回`,
  unknown: (kind) => `还没有显示“${kind}”的方式，先给出原文`,
  arriving: "显示方式正在载入",
  unread: (kind) => `“${kind}”的数据读不懂`,
  unreadKept: "最新的数据读不懂，这里仍是上一份",
  threw: "这一块没能显示出来",
  panelThrew: (title) => `“${title}”没能显示出来`,
  unharmed: "其余内容不受影响。",
  raw: (kind) => `${kind} 的数据`,
  tooDeep: "里面套得太深，没有继续展开",
  rest: (count) => `再显示 ${count} 块`,
  yes: "是",
  no: "否",
};

const displayEnglish: DisplayWords = {
  panels: "Extension panels",
  states: { live: "Updating", idle: "Nothing new", done: "Finished", stopped: "No longer updating", withdrawn: "Withdrawn" },
  actions: { refresh: "Get it again", stop: "Stop updating", resume: "Resume updating", dismiss: "Remove" },
  more: "More actions",
  actionFailed: "That did not work. Try again.",
  stoppedNote: "This is how it stood before it stopped.",
  trouble: "Something went wrong while updating",
  waiting: "Waiting for its first content",
  nothing: "Nothing to show right now",
  hold: "Hold this version to read it",
  release: "Show the latest",
  held: "Held at this version",
  missed: (count) => count === 1 ? "1 update since" : `${count} updates since`,
  from: "From",
  open: "Open what this is about",
  withdrawn: (title) => `${title} was withdrawn`,
  unknown: (kind) => `No way to draw “${kind}” yet, so here is what it says`,
  arriving: "Loading the way to draw this",
  unread: (kind) => `The data for “${kind}” could not be read`,
  unreadKept: "The latest data could not be read. This is the version before it.",
  threw: "This part could not be drawn",
  panelThrew: (title) => `“${title}” could not be drawn`,
  unharmed: "Everything else is unaffected.",
  raw: (kind) => `Data of ${kind}`,
  tooDeep: "Nested too deeply to go on",
  rest: (count) => count === 1 ? "Show 1 more part" : `Show ${count} more parts`,
  yes: "Yes",
  no: "No",
};

export const displayWords = defineWords("displays", displayChinese, displayEnglish);
