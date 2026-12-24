/** The pages to show around the one in hand, with null where some are left out. The row keeps the same number of places while one goes through it. */
export function pageRange(page: number, count: number, around = 1): (number | null)[] {
  const places = around * 2 + 5, all = (from: number, to: number) => Array.from({ length: to - from + 1 }, (_, at) => from + at);
  if (count <= places) return all(1, count);
  const low = Math.max(page - around, 1), high = Math.min(page + around, count), left = low > 3, right = high < count - 2, side = places - 2;
  if (!left) return [...all(1, side), null, count];
  if (!right) return [1, null, ...all(count - side + 1, count)];
  return [1, null, ...all(low, high), null, count];
}
