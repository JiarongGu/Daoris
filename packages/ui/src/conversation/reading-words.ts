// The words of the reading aids: the question kept in sight, the ways back, and the trail behind an answer. Chinese first, English with the same keys.
import { createContext, use } from "react";
import { useConversationSettings } from "./provider";

export const readingWordsZh = {
  /** 停在顶上的提问 */
  asked: "正在看的回答，对应这一问", toAsk: (text: string) => `回到这一问：${text}`, toSection: (text: string) => `回到这一节的开头：${text}`, previousAsk: "上一段问答", nextAsk: "下一段问答", place: (n: number, all: number) => `第 ${n} 问，共 ${all} 问`,
  /** 回信晚到：它接着的那一问，和从那一问过去的路 */
  late: "接着前面这一问", lateOf: (n: number) => `接着前面 ${n} 件事`, lateSent: "接着前面派出的", later: "后来的回答", toLater: (text: string) => `去看后来的回答：${text}`, toOrigin: "去看它回应的那一处", toReply: "去看回信在哪里",
  attached: (names: string) => `附件：${names}`,
  /** 来回跳 */
  back: "回到刚才读的地方", toStart: "回到这一答的开头", show: "去看正在做的",
  /** 过程 */
  trail: "做事的过程", steps: (n: number) => `过程，共 ${n} 步`, thought: (time: string) => `想了 ${time}`, sent: (n: number) => `派出 ${n} 件`, questions: (n: number) => `问了 ${n} 件`, brought: (n: number) => `收到 ${n} 条回复`, over: (time: string) => `历时 ${time}`, foldTrail: "收起过程", step: (n: number) => `第 ${n} 步`, among: (n: number) => `等 ${n} 个文件`, changed: "这段里改过的文件", review: "在旁边看改动",
  /** 长度 */
  letters: (n: number) => `共 ${n.toLocaleString("zh-CN")} 字`, rows: (n: number) => `${n} 行`, results: (n: number) => `${n} 条`,
};

export type ReadingWords = typeof readingWordsZh;

const many = (n: number, one: string) => `${n.toLocaleString("en")} ${one}${n === 1 ? "" : "s"}`;

export const readingWordsEn: ReadingWords = {
  asked: "The question this answers", toAsk: text => `Back to the question: ${text}`, toSection: text => `Back to the start of this section: ${text}`, previousAsk: "Previous exchange", nextAsk: "Next exchange", place: (n, all) => `Question ${n} of ${all}`,
  late: "Back to an earlier question", lateOf: n => `Back to ${many(n, "earlier thing")}`, lateSent: "Back to a part handed out earlier", later: "Later answer", toLater: text => `To the later answer: ${text}`, toOrigin: "To what it answers", toReply: "Where the reply was read",
  attached: names => `Attached: ${names}`,
  back: "Back to where you were", toStart: "To the start of this answer", show: "Show what is running",
  trail: "How it got there", steps: n => many(n, "step"), thought: time => `thought for ${time}`, sent: n => `handed out ${many(n, "part")}`, questions: n => `asked ${many(n, "question")}`, brought: n => `got ${n.toLocaleString("en")} ${n === 1 ? "reply" : "replies"}`, over: time => `over ${time}`, foldTrail: "Hide the steps", step: n => `Step ${n}`, among: n => `and ${many(n - 1, "other file")}`, changed: "Files changed here", review: "Review beside",
  letters: n => many(n, "character"), rows: n => many(n, "line"), results: n => many(n, "result"),
};

const Changed = createContext<Partial<ReadingWords> | undefined>(undefined);
/** 换掉这里的字。没写的保留原样，语言跟着 `ConversationProvider` 走。 */
export const ReadingWordsProvider = Changed.Provider;

export function useReadingWords(): ReadingWords {
  const { locale } = useConversationSettings(), changed = use(Changed), base = locale.toLowerCase().startsWith("zh") ? readingWordsZh : readingWordsEn;
  return changed ? { ...base, ...changed } : base;
}
