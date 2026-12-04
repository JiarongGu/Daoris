/// A list's filter: Views marks the rows that have a box (their class holds `filter`) where the list is long enough, and the page draws it there and counts nothing.
/// The box narrows what the owner sees of a row (its words), whatever the case.
export function marked(row: { class?: string }, name: string): boolean {
  return row.class?.split(" ").includes(name) ?? false;
}

export function matches(said: string, query: string): boolean {
  const words = query.trim().toLowerCase();
  return words === "" || said.toLowerCase().includes(words);
}
