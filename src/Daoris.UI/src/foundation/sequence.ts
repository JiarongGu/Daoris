/**
 * 两串东西的比对：哪一项对上哪一项。代码的行、句子里的词、文档的块都用这一份；
 * 怎么切开、对完怎么说，由各处自己定。
 */

/** 超过这么多步还没走通，就当成整段替换。 */
const MYERS_LIMIT = 1200;

function myers(
  a: Int32Array, b: Int32Array, aFrom: number, aTo: number, bFrom: number, bTo: number, match: Int32Array,
): void {
  const n = aTo - aFrom;
  const m = bTo - bFrom;
  const max = Math.min(n + m, MYERS_LIMIT);
  const middle = max + 1;
  const reach = new Int32Array(2 * max + 3);
  const trace: Int32Array[] = [];
  let depth = -1;
  search: for (let d = 0; d <= max; d++) {
    // 只留这一步会回看的那一窄条，中心在 d + 1。
    trace.push(reach.slice(middle - d - 1, middle + d + 2));
    for (let k = -d; k <= d; k += 2) {
      const down = k === -d || (k !== d && reach[middle + k - 1] < reach[middle + k + 1]);
      let x = down ? reach[middle + k + 1] : reach[middle + k - 1] + 1;
      let y = x - k;
      while (x < n && y < m && a[aFrom + x] === b[bFrom + y]) { x++; y++; }
      reach[middle + k] = x;
      if (x >= n && y >= m) { depth = d; break search; }
    }
  }
  if (depth < 0) return;
  let x = n;
  let y = m;
  for (let d = depth; d > 0; d--) {
    const row = trace[d];
    const center = d + 1;
    const k = x - y;
    const down = k === -d || (k !== d && row[center + k - 1] < row[center + k + 1]);
    const before = down ? k + 1 : k - 1;
    const fromX = row[center + before];
    const fromY = fromX - before;
    while (x > fromX && y > fromY) { x--; y--; match[aFrom + x] = bFrom + y; }
    x = fromX;
    y = fromY;
  }
  while (x > 0 && y > 0) { x--; y--; match[aFrom + x] = bFrom + y; }
}

function align(
  a: Int32Array, b: Int32Array, aFrom: number, aTo: number, bFrom: number, bTo: number, match: Int32Array, anchored: boolean,
): void {
  while (aFrom < aTo && bFrom < bTo && a[aFrom] === b[bFrom]) match[aFrom++] = bFrom++;
  while (aFrom < aTo && bFrom < bTo && a[aTo - 1] === b[bTo - 1]) match[--aTo] = --bTo;
  if (aFrom === aTo || bFrom === bTo) return;
  if (!anchored) {
    myers(a, b, aFrom, aTo, bFrom, bTo, match);
    return;
  }

  // 两边都恰好出现一次的项是可靠的锚。
  const seen = new Map<number, { a: number; b: number }>();
  for (let index = aFrom; index < aTo; index++) {
    const known = seen.get(a[index]);
    if (known) known.a = -2;
    else seen.set(a[index], { a: index, b: -1 });
  }
  for (let index = bFrom; index < bTo; index++) {
    const known = seen.get(b[index]);
    if (known) known.b = known.b === -1 ? index : -2;
  }
  const anchors: { a: number; b: number }[] = [];
  for (const pair of seen.values()) if (pair.a >= 0 && pair.b >= 0) anchors.push(pair);
  if (!anchors.length) {
    myers(a, b, aFrom, aTo, bFrom, bTo, match);
    return;
  }

  // Map 按插入序遍历，所以锚已按 a 排好；取 b 的最长递增子序列。
  const tails: number[] = [];
  const back = new Int32Array(anchors.length).fill(-1);
  for (let index = 0; index < anchors.length; index++) {
    let low = 0;
    let high = tails.length;
    while (low < high) {
      const middle = (low + high) >> 1;
      if (anchors[tails[middle]].b < anchors[index].b) low = middle + 1;
      else high = middle;
    }
    if (low > 0) back[index] = tails[low - 1];
    tails[low] = index;
  }
  const chain: number[] = [];
  for (let at = tails[tails.length - 1]; at >= 0; at = back[at]) chain.push(at);
  chain.reverse();

  let aAt = aFrom;
  let bAt = bFrom;
  for (const index of chain) {
    const anchor = anchors[index];
    align(a, b, aAt, anchor.a, bAt, anchor.b, match, anchored);
    match[anchor.a] = anchor.b;
    aAt = anchor.a + 1;
    bAt = anchor.b + 1;
  }
  align(a, b, aAt, aTo, bAt, bTo, match, anchored);
}

/**
 * 返回 `before` 的每一项对上 `after` 的哪一项，没对上为 -1。
 * `anchored` 时先对齐两边都只出现一次的项（patience），代码的行这样比最好读；关掉就只求最长的公共部分，适合行文的字词。
 */
export function alignSequences(before: readonly string[], after: readonly string[], anchored = true): Int32Array {
  const ids = new Map<string, number>();
  const encode = (items: readonly string[]) => {
    const codes = new Int32Array(items.length);
    for (let index = 0; index < items.length; index++) {
      let id = ids.get(items[index]);
      if (id === undefined) ids.set(items[index], id = ids.size);
      codes[index] = id;
    }
    return codes;
  };
  const a = encode(before);
  const b = encode(after);
  const match = new Int32Array(a.length).fill(-1);
  align(a, b, 0, a.length, 0, b.length, match, anchored);
  return match;
}
