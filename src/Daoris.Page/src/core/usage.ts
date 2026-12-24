import type { Cast, Fill, ProviderView, Quota, ReportedAccount, Row, TurnReading, UsageDay } from "../gen/views.ts";
import { daysThrough, ms, today, total, type Reading } from "./chart.ts";

/// What the recorded use can be told apart by. A day's row carries all five, so each is a sum of rows and never an estimate.
export const dimensions = ["model", "provider", "account", "role", "repository"] as const;
export type Dimension = typeof dimensions[number];

export type Amount = {
  input: Reading; output: Reading; turns: number;
  /// Turns whose input or output nobody reported. With any, the sums are the least the amounts can be.
  unread: number;
};

const missing = (turn: TurnReading) => turn.input == null || turn.output == null;

export const amountOf = (rows: readonly UsageDay[]): Amount => ({
  input: total(rows.map(row => row.input ?? undefined)), output: total(rows.map(row => row.output ?? undefined)),
  turns: rows.reduce((sum, row) => sum + row.readings.length, 0),
  unread: rows.reduce((sum, row) => sum + row.readings.filter(missing).length, 0),
});

/// The run of the agent at work, and what it last told of its window.
export type RunReading = { run?: number; live?: Fill };

/// The lines a page has of one conversation, each with those under it. A chat of several weaves the lines of all of them into one page.
export const ownLines = (rows: Pick<ReadonlyMap<string, Row>, "get">, session: string, page = session): string[] => {
  const mixed = page !== session || !!rows.get(session)?.seats;
  return rows.get("place/" + page)?.children.filter(id => !mixed || id.startsWith(session + "/")).flatMap(id => [id, ...rows.get(id)?.children ?? []]) ?? [];
};

/// The last measure of how full a conversation's window is. It stands on the line of the run that gave it, under the turn it belongs to.
/// An agent that has opened since and told nothing has no reading: the one before it filled another window. One opened only to write a summary fills a
/// window of its own, so it never counts. `page` is where its lines stand, which is another conversation's in a chat of several.
export function readingOf(rows: Pick<ReadonlyMap<string, Row>, "get">, session: string, page = session): RunReading | undefined {
  const last = ownLines(rows, session, page).flatMap(id => rows.get(id)?.evidence ?? []).findLast(({ fill, opening }) => (fill || opening) && !opening?.summary);
  // Store.glean compares snapshots by identity. Reuse the fact until the next update.
  return last?.fill ?? last?.opening;
}
/// How much the maker counted in the window. One that told only the parts has counted at least their sum. What is loaded on demand is not in there yet.
export function countOf({ tokens, categories = [] }: Pick<Fill, "tokens" | "categories">): number | undefined {
  const held = categories.filter(item => !item.deferred && item.tokens > 0);
  return tokens ?? (held.length ? held.reduce((sum, item) => sum + item.tokens, 0) : undefined);
}

/// The account a conversation works on, as its maker last told of it. One that names no account goes by the maker's own.
export const accountOf = (providers: readonly ProviderView[] = [], { provider, account }: Cast): ReportedAccount | undefined => {
  const maker = providers.find(item => item.provider === provider);
  return maker && [...maker.accounts, ...maker.reported].find(({ name }) => (name ?? "") === (account ?? ""));
};

export const both = ({ input, output }: Amount): Reading => total([input, output]);

/// The name a row has along one dimension, or nothing where it has none: a conversation with no repository, a model nobody reported.
/// Two makers may each have an account of the same name, so an account is known by both.
export const nameIn = (row: UsageDay, by: Dimension): string | undefined =>
  by === "account" ? row.provider + " · " + (row.account ?? "") : row[by] || undefined;

/// The rows under one key along a dimension. The key of the unnamed ones is empty.
export function grouped(rows: readonly UsageDay[], by: Dimension): Map<string, UsageDay[]> {
  const found = new Map<string, UsageDay[]>();
  for (const row of rows) {
    const key = nameIn(row, by) ?? "", list = found.get(key);
    if (list) list.push(row); else found.set(key, [row]);
  }
  return found;
}

/// Every day from the first recorded to today, the ones with no work included, so the last days end now and not where the work did. `latest` keeps that
/// many at the end. A host whose day is already the next one keeps it.
export function daily(rows: readonly UsageDay[], latest?: number): { day: string; rows: UsageDay[] }[] {
  const known = new Map<string, UsageDay[]>();
  for (const row of rows) known.set(row.day, [...known.get(row.day) ?? [], row]);
  if (!known.size) return [];
  const days = daysThrough([...known.keys(), today()]);
  return (latest ? days.slice(-latest) : days).map(day => ({ day, rows: known.get(day) ?? [] }));
}

export type Reset = {
  at: string; provider: string;
  /// Who gets room again at this instant, and in which of their windows. `turn` is a limit a turn ran into.
  accounts: { name?: string; windows: Quota[]; turn: boolean }[];
  /// One of them can do nothing until then.
  blocked: boolean;
};

/// Each instant at which a provider gives room again, once, with everyone it gives it to.
export function resetsOf(providers: readonly ProviderView[]): Reset[] {
  const found = new Map<string, Reset>();
  for (const { provider, accounts, reported } of providers) {
    for (const { name, usage, limit } of [...accounts, ...reported]) {
      const add = (at: string, blocked: boolean, window?: Quota) => {
        const key = provider + "/" + ms(at), reset = found.get(key) ?? { at, provider, accounts: [], blocked: false };
        found.set(key, reset);
        reset.blocked ||= blocked;
        let account = reset.accounts.find(a => a.name === name);
        if (!account) reset.accounts.push(account = { name, windows: [], turn: false });
        if (window) account.windows.push(window); else account.turn = true;
      };
      for (const { quota } of usage) if (quota.resets) add(quota.resets, quota.blocks, quota);
      if (limit?.resets) add(limit.resets, true);
    }
  }
  return [...found.values()].sort((a, b) => ms(a.at) - ms(b.at));
}
