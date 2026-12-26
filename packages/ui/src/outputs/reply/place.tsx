// 把“这次回复的产出”放进会话流：交出它们的那一轮说完的地方，那一轮的小结上面。
import type { ConversationEntry } from "../../conversation/types";
import { isAhead, startsTurn } from "../../conversation/core/story";
import { byTurn, isShownInReply, outputText } from "../core/gather.ts";
import type { OutputItem } from "../types.ts";
import { ReplyOutputs, type ReplyOutputsProps } from "./ReplyOutputs.tsx";

const kept = new WeakMap<ConversationEntry, { most: number | undefined; text?: string; entry: ConversationEntry }>();

/** 会话流里那一条的编号。 */
export const replyOutputsId = (turn: string): string => `${turn}:outputs`;

/**
 * 给会话流用的条目：原来的一条不动，每次有了回复，说完的话下面就多一条交付，在这一轮的小结上面。没有交付的那次什么都不画。
 * 传入 items 时，会话查找也能找到交付；做完以后又发生的事，例如压缩了会话、换了人接手，都排在交付后面。可查文字没变的回复沿用原条目。
 */
export function withReplyOutputs(entries: readonly ConversationEntry[], { most, items }: Pick<ReplyOutputsProps, "most"> & { items?: readonly OutputItem[] } = {}): ConversationEntry[] {
  const groups = items && byTurn(items);
  const out: ConversationEntry[] = [];
  let ask: ConversationEntry | undefined, answered = false, end = 0;
  // 这次回复里每一条说完的地方，和每一轮的小结上面那一处。最后一样东西是哪一条做的，就放在那一条所在一轮的末尾。
  let ends: { entries: Set<string>; at: number }[] = [], open = new Set<string>();
  const close = () => {
    if (!ask) return;
    const turn = ask.id;
    let own = kept.get(ask);
    const made = groups?.get(turn)?.filter(isShownInReply), text = made?.map(item => outputText(item)).join("\n") || undefined;
    const madeIn = (entries: Set<string>) => !!made?.some(({ entry }) => entry !== undefined && entries.has(entry)), last = madeIn(open) ? undefined : ends.findLast(({ entries }) => madeIn(entries));
    if (!own || own.most !== most || own.text !== text) kept.set(ask, own = { most, text, entry: { id: replyOutputsId(turn), kind: "custom", text, render: () => <ReplyOutputs turn={turn} {...(most === undefined ? {} : { most })} /> } });
    out.splice(last?.at ?? end, 0, own.entry);
  };
  for (const entry of entries) {
    // 连着说的几句是同一次提问，中间不插东西。
    if (startsTurn(entry)) { if (answered) close(); ask = entry; answered = false; ends = []; open = new Set(); } else if (!isAhead(entry)) answered = true;
    out.push(entry);
    open.add(entry.id);
    // 排着队的话留在最后，这一轮的小结收在交付下面。
    if (entry.kind === "turn") { ends.push({ entries: open, at: end }); open = new Set(); }
    else if (!isAhead(entry)) end = out.length;
  }
  // 刚发出、还没人答的那句留在最末，会话流才认得出要停在它上面。
  if (answered) close();
  return out;
}
