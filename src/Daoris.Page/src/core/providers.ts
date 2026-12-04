import { matches } from "./filter.ts";

/// The provider list narrows its rows by what the owner sees of them (the provider's name and its short line).
export function filterProviders<T extends { said: string }>(rows: T[], query: string): T[] {
  return rows.filter((row) => matches(row.said, query));
}
