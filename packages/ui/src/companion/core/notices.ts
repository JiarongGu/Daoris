import { momentOf } from "../base.ts";
import type { DesktopNotice } from "../types.ts";

export interface NoticePile {
  id: string;
  name?: string;
  /** 露在最上面的那一条在第一个。 */
  notices: DesktopNotice[];
}

const urgency = (notice: DesktopNotice): number => (notice.kind === "needs-you" ? 0 : notice.kind === "failed" || notice.kind === "limit" ? 1 : 2);
const timeOf = (notice: DesktopNotice): number => momentOf(notice.at) ?? 0;
const byWeight = (a: DesktopNotice, b: DesktopNotice): number => urgency(a) - urgency(b) || timeOf(b) - timeOf(a);

/** 同一处来的叠成一叠。等你处理的在最前，其余新的在前；还没到提醒时刻的先不出现。 */
export function pileNotices(notices: readonly DesktopNotice[], now: number): NoticePile[] {
  const piles = new Map<string, NoticePile>();
  for (const notice of notices) {
    if ((momentOf(notice.snoozedUntil) ?? 0) > now) continue;
    // 没写来源的各自成叠，编号前加个记号，免得和来源撞上。
    const id = notice.source?.id ?? `:${notice.id}`;
    const pile = piles.get(id);
    if (pile) pile.notices.push(notice);
    else piles.set(id, { id, notices: [notice], ...(notice.source ? { name: notice.source.name } : {}) });
  }
  for (const pile of piles.values()) pile.notices.sort(byWeight);
  return [...piles.values()].sort((a, b) => byWeight(a.notices[0]!, b.notices[0]!));
}
