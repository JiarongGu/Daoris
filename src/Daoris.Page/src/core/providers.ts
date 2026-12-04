/// The provider list stays usable with many providers: a filter box appears once the list is longer than a screenful, and it narrows the rows by what the owner sees
/// of them (the provider's name and its short line), whatever the case.
const screenful = 6;

export function filterShown(count: number): boolean {
  return count > screenful;
}

export function matches(said: string, query: string): boolean {
  const words = query.trim().toLowerCase();
  return words === "" || said.toLowerCase().includes(words);
}

export function filterProviders<T extends { said: string }>(rows: T[], query: string): T[] {
  return rows.filter((row) => matches(row.said, query));
}
