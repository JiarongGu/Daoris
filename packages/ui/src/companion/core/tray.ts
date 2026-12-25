import { momentOf } from "../base.ts";
import type { CompanionStatus, TrayItem } from "../types.ts";

export interface TrayGroups { waiting: TrayItem[]; going: TrayItem[]; past: TrayItem[] }

const newest = (a: TrayItem, b: TrayItem): number => (momentOf(b.at) ?? 0) - (momentOf(a.at) ?? 0);

/** 等你的、正在做的、做完的。出错也算等你，因为没有人接着做。 */
export function groupTray(items: readonly TrayItem[]): TrayGroups {
  const groups: TrayGroups = { waiting: [], going: [], past: [] };
  for (const item of items) {
    if (item.state === "waiting" || item.state === "failed") groups.waiting.push(item);
    else if (item.state === "running" || item.state === "queued" || item.state === "paused") groups.going.push(item);
    else groups.past.push(item);
  }
  groups.waiting.sort(newest);
  groups.past.sort(newest);
  return groups;
}

/** 托盘图标该是什么样子。离线与暂停先说，因为它们决定别的事能不能动。 */
export function trayStatus(items: readonly TrayItem[], { paused, offline }: { paused?: boolean | undefined; offline?: boolean | undefined } = {}): CompanionStatus {
  if (offline) return "offline";
  if (items.some((item) => item.state === "waiting")) return "needs-you";
  if (items.some((item) => item.state === "failed")) return "trouble";
  if (paused) return "paused";
  return items.some((item) => item.state === "running") ? "working" : "idle";
}
