import type { Person } from "./types.ts";

export interface PollOption {
  id: string;
  text: string;
  note?: string;
  /** 投给它的人。匿名投票不要给，改给 votes。 */
  voters?: readonly Person[];
  votes?: number;
}

export interface PollResult {
  option: PollOption;
  votes: number;
  /** 0 到 1。单选以总票数为底，多选以投票人数为底。 */
  share: number;
  leading: boolean;
}

export interface PollTally {
  results: PollResult[];
  votes: number;
  voters: number;
  /** 还没有人投时为空；多于一项就是平票。 */
  leaders: PollOption[];
}

/** 计票。多选必须知道有多少人投过，匿名多选请给出 voterCount。 */
export function tallyPoll(options: readonly PollOption[], mode: "single" | "multiple" = "single", voterCount?: number): PollTally {
  const counts = options.map((option) => option.votes ?? option.voters?.length ?? 0);
  const votes = counts.reduce((sum, count) => sum + count, 0);
  const known = new Set(options.flatMap((option) => option.voters ?? []).map((person) => person.id)).size;
  const top = Math.max(0, ...counts);
  const voters = voterCount ?? (mode === "single" ? votes : known || top);
  const bottom = mode === "single" ? votes : voters;
  const results = options.map((option, index) => {
    const count = counts[index] ?? 0;
    return { option, votes: count, share: bottom > 0 ? Math.min(count / bottom, 1) : 0, leading: count > 0 && count === top };
  });
  return { results, votes, voters, leaders: results.filter((result) => result.leading).map((result) => result.option) };
}
