import type { TextAnchor } from "./anchor.ts";
import type { RevisionText } from "./revise.ts";

/** 写批注、提建议的一方。智能体与人用同一套，只在名字旁说明。 */
export interface Person {
  id: string;
  name: string;
  avatar?: string;
  kind?: "person" | "agent";
  /** 名字旁的一句身份，例如“终审”。 */
  role?: string;
}

export type Moment = number | string | Date;

export type HighlightTone = "yellow" | "green" | "blue" | "pink" | "purple";
export const highlightTones: readonly HighlightTone[] = ["yellow", "green", "blue", "pink", "purple"];

export interface Comment {
  id: string;
  author: Person;
  at: Moment;
  text: string;
  edited?: boolean;
  /** 发送中与没发出去。没有这一项就是已送达。 */
  state?: "sending" | "failed";
}

/** 钉在一段原文上的标注。没有 comments 就只是划线；没有 anchor 就是挂在别的东西旁边的讨论，例如一张图、一个日期。 */
export interface Annotation {
  id: string;
  anchor?: TextAnchor;
  author: Person;
  at: Moment;
  tone?: HighlightTone;
  comments?: Comment[];
  /** 解决之后正文里不再标出，列表里仍可找到。 */
  resolved?: { by: Person; at: Moment };
}

export interface Revision extends RevisionText {
  author: Person;
  at: Moment;
  /** 为什么这样改。 */
  reason?: string;
}

