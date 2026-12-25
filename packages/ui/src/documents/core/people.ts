import { fullTime as fullTimeOf } from "../../foundation/format.ts";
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

/** 钉在一段原文上的标注。没有 comments 就只是划线。 */
export interface Annotation {
  id: string;
  anchor: TextAnchor;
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

/** 刚过去的说“几分钟前”，隔天的说日期。 */
export function whenText(moment: Moment, now: number, locale: string): string {
  const time = new Date(moment);
  const gone = (now - time.getTime()) / 1000;
  if (Number.isNaN(gone)) return String(moment);
  if (Math.abs(gone) < 86400 * 2) {
    const relative = new Intl.RelativeTimeFormat(locale, { numeric: "auto" });
    if (Math.abs(gone) < 60) return relative.format(0, "second");
    if (Math.abs(gone) < 3600) return relative.format(-Math.round(gone / 60), "minute");
    if (Math.abs(gone) < 86400) return relative.format(-Math.round(gone / 3600), "hour");
    return relative.format(-Math.round(gone / 86400), "day");
  }
  const sameYear = time.getFullYear() === new Date(now).getFullYear();
  return new Intl.DateTimeFormat(locale, { ...(sameYear ? {} : { year: "numeric" }), month: "long", day: "numeric" }).format(time);
}

export const fullTime = (moment: Moment, locale: string): string => fullTimeOf(moment, locale) || String(moment);
