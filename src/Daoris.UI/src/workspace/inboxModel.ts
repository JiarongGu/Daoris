import type { ReactNode } from "react";
import type { Person, TimeInput } from "./types.ts";

export interface InboxAction {
  id: string;
  label: string;
  tone?: "primary" | "plain" | "danger";
}

export interface InboxItem {
  id: string;
  title: string;
  body?: string;
  actors?: readonly Person[];
  at: TimeInput;
  unread?: boolean;
  /** 直接提到了我。 */
  mentioned?: boolean;
  /** 等我处理；处理完由外面去掉。 */
  waiting?: boolean;
  /** 来自哪里，例如「场地布置」。 */
  source?: string;
  icon?: ReactNode;
  actions?: readonly InboxAction[];
}

export interface InboxFilter {
  id: string;
  label: string;
  test: (item: InboxItem) => boolean;
  /** 筛完没有内容时说什么。 */
  empty?: string;
}

export const INBOX_FILTERS: readonly InboxFilter[] = [
  { id: "all", label: "全部", test: () => true, empty: "收件箱是空的" },
  { id: "waiting", label: "待我处理", test: (item) => item.waiting === true, empty: "没有等你处理的事" },
  { id: "unread", label: "未读", test: (item) => item.unread === true, empty: "都看过了" },
  { id: "mentioned", label: "提到我", test: (item) => item.mentioned === true, empty: "没有人提到你" },
];

export interface SnoozeChoice {
  id: string;
  label: string;
  until: Date;
}

/** 稍后提醒的几个时间；已经过去的不列出来。 */
export function snoozeChoices(now: number): SnoozeChoice[] {
  const at = (days: number, hour: number) => {
    const date = new Date(now);
    date.setDate(date.getDate() + days);
    date.setHours(hour, 0, 0, 0);
    return date;
  };
  const day = new Date(now).getDay();
  const toMonday = (8 - day) % 7 || 7;
  const choices: SnoozeChoice[] = [{ id: "hour", label: "一小时后", until: new Date(now + 3_600_000) }];
  if (new Date(now).getHours() < 17) choices.push({ id: "evening", label: "今天傍晚", until: at(0, 18) });
  choices.push({ id: "tomorrow", label: "明天上午", until: at(1, 9) });
  if (toMonday > 1) choices.push({ id: "monday", label: "下周一上午", until: at(toMonday, 9) });
  return choices;
}
