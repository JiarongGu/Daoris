/*
  把一段文字画成二维码的点阵。只用字节模式、中等纠错，版本 1 到 20，够放六百多字节的链接。
  在本机算，链接不会发给别人的画图服务。
*/

/** 每个版本每块的纠错字节数，与分成几块。纠错等级 M，下标是版本减一。 */
const guard = [10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26];
const blocks = [1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16];

/** 除去定位、校正、时序与格式之后，还能放多少位。 */
function roomOf(version: number): number {
  let bits = (16 * version + 128) * version + 64;
  if (version >= 2) {
    const marks = Math.floor(version / 7) + 2;
    bits -= (25 * marks - 10) * marks - 55;
    if (version >= 7) bits -= 36;
  }
  return bits;
}
const bytesOf = (version: number) => (roomOf(version) >> 3) - guard[version - 1]! * blocks[version - 1]!;

function multiply(a: number, b: number): number {
  let out = 0;
  for (let bit = 7; bit >= 0; bit -= 1) {
    out = out << 1 ^ (out >>> 7) * 0x11d;
    out ^= (b >>> bit & 1) * a;
  }
  return out;
}

function divisor(degree: number): number[] {
  const out = Array<number>(degree - 1).fill(0).concat(1);
  let root = 1;
  for (let i = 0; i < degree; i += 1) {
    for (let j = 0; j < degree; j += 1) out[j] = multiply(out[j]!, root) ^ (out[j + 1] ?? 0);
    root = multiply(root, 2);
  }
  return out;
}

function remainder(data: readonly number[], by: readonly number[]): number[] {
  const out = by.map(() => 0);
  for (const byte of data) {
    const factor = byte ^ out.shift()!;
    out.push(0);
    by.forEach((one, at) => { out[at]! ^= multiply(one, factor); });
  }
  return out;
}

/** 装进数据、补满，再切块、加纠错、交错。 */
function codewords(bytes: Uint8Array, version: number): number[] {
  const bits: number[] = [];
  const put = (value: number, count: number) => { for (let at = count - 1; at >= 0; at -= 1) bits.push(value >>> at & 1); };
  const room = bytesOf(version) * 8;
  put(4, 4);
  put(bytes.length, version < 10 ? 8 : 16);
  bytes.forEach((byte) => put(byte, 8));
  put(0, Math.min(4, room - bits.length));
  put(0, (8 - bits.length % 8) % 8);
  for (let pad = 0xec; bits.length < room; pad ^= 0xec ^ 0x11) put(pad, 8);
  const data = Array.from({ length: bits.length / 8 }, (_, at) => bits.slice(at * 8, at * 8 + 8).reduce((sum, bit) => sum << 1 | bit, 0));

  const count = blocks[version - 1]!, extra = guard[version - 1]!, whole = roomOf(version) >> 3;
  const short = count - whole % count, size = Math.floor(whole / count) - extra, by = divisor(extra);
  const parts: { data: number[]; extra: number[] }[] = [];
  for (let at = 0, from = 0; at < count; at += 1) {
    const part = data.slice(from, from += size + (at < short ? 0 : 1));
    parts.push({ data: part, extra: remainder(part, by) });
  }
  const out: number[] = [];
  for (let at = 0; at <= size; at += 1) for (const part of parts) if (at < part.data.length) out.push(part.data[at]!);
  for (let at = 0; at < extra; at += 1) for (const part of parts) out.push(part.extra[at]!);
  return out;
}

const masks: readonly ((x: number, y: number) => boolean)[] = [
  (x, y) => (x + y) % 2 === 0,
  (_, y) => y % 2 === 0,
  (x) => x % 3 === 0,
  (x, y) => (x + y) % 3 === 0,
  (x, y) => (Math.floor(x / 3) + Math.floor(y / 2)) % 2 === 0,
  (x, y) => x * y % 2 + x * y % 3 === 0,
  (x, y) => (x * y % 2 + x * y % 3) % 2 === 0,
  (x, y) => ((x + y) % 2 + x * y % 3) % 2 === 0,
];

/** 难认的程度：长条、方块、像定位角的花样、黑白失衡。越小越好认。 */
function difficulty(grid: readonly (readonly boolean[])[]): number {
  const size = grid.length, lines = [...grid, ...grid.map((_, x) => grid.map((row) => row[x]!))];
  let total = 0, dark = 0;
  for (const line of lines) {
    let run = 0;
    for (let at = 0; at < size; at += 1) {
      run = at && line[at] === line[at - 1] ? run + 1 : 1;
      if (run === 5) total += 3; else if (run > 5) total += 1;
    }
    const text = line.map(Number).join("");
    for (const figure of ["10111010000", "00001011101"]) for (let at = text.indexOf(figure); at >= 0; at = text.indexOf(figure, at + 1)) total += 40;
  }
  for (let y = 0; y < size; y += 1) for (let x = 0; x < size; x += 1) {
    if (grid[y]![x]) dark += 1;
    if (x && y && grid[y]![x] === grid[y - 1]![x] && grid[y]![x] === grid[y]![x - 1] && grid[y]![x] === grid[y - 1]![x - 1]) total += 3;
  }
  return total + Math.floor(Math.abs(dark * 20 - size * size * 10) / (size * size)) * 10;
}

/** 一行一行的点阵，true 是深色。放不下时没有结果。四周的留白由画的人加。 */
export function qrMatrix(text: string): boolean[][] | undefined {
  const bytes = new TextEncoder().encode(text);
  let version = 1;
  while (version <= 20 && bytes.length > bytesOf(version) - (version < 10 ? 2 : 3)) version += 1;
  if (version > 20 || !text) return undefined;

  const size = version * 4 + 17;
  const grid = Array.from({ length: size }, () => Array<boolean>(size).fill(false));
  const taken = Array.from({ length: size }, () => Array<boolean>(size).fill(false));
  const set = (x: number, y: number, dark: boolean) => { if (x >= 0 && y >= 0 && x < size && y < size) { grid[y]![x] = dark; taken[y]![x] = true; } };

  for (let at = 0; at < size; at += 1) { set(6, at, at % 2 === 0); set(at, 6, at % 2 === 0); }
  for (const [cx, cy] of [[3, 3], [size - 4, 3], [3, size - 4]] as const)
    for (let dy = -4; dy <= 4; dy += 1) for (let dx = -4; dx <= 4; dx += 1) {
      const far = Math.max(Math.abs(dx), Math.abs(dy));
      set(cx + dx, cy + dy, far !== 2 && far !== 4);
    }
  if (version > 1) {
    const count = Math.floor(version / 7) + 2, step = Math.floor((version * 8 + count * 3 + 5) / (count * 4 - 4)) * 2;
    const spots = [6, ...Array.from({ length: count - 1 }, (_, at) => size - 7 - (count - 2 - at) * step)];
    spots.forEach((y, row) => spots.forEach((x, column) => {
      if (row === 0 && (column === 0 || column === count - 1) || row === count - 1 && column === 0) return;
      for (let dy = -2; dy <= 2; dy += 1) for (let dx = -2; dx <= 2; dx += 1) set(x + dx, y + dy, Math.max(Math.abs(dx), Math.abs(dy)) !== 1);
    }));
  }
  if (version >= 7) {
    let rest = version;
    for (let i = 0; i < 12; i += 1) rest = rest << 1 ^ (rest >>> 11) * 0x1f25;
    const bits = version << 12 | rest;
    for (let i = 0; i < 18; i += 1) { const a = size - 11 + i % 3, b = Math.floor(i / 3), dark = (bits >>> i & 1) === 1; set(a, b, dark); set(b, a, dark); }
  }
  const format = (mask: number) => {
    let rest = mask;
    for (let i = 0; i < 10; i += 1) rest = rest << 1 ^ (rest >>> 9) * 0x537;
    const bits = (mask << 10 | rest) ^ 0x5412, bit = (at: number) => (bits >>> at & 1) === 1;
    for (let i = 0; i <= 5; i += 1) set(8, i, bit(i));
    set(8, 7, bit(6)); set(8, 8, bit(7)); set(7, 8, bit(8));
    for (let i = 9; i < 15; i += 1) set(14 - i, 8, bit(i));
    for (let i = 0; i < 8; i += 1) set(size - 1 - i, 8, bit(i));
    for (let i = 8; i < 15; i += 1) set(8, size - 15 + i, bit(i));
    set(8, size - 8, true);
  };
  format(0);

  const data = codewords(bytes, version);
  let at = 0;
  for (let right = size - 1; right >= 1; right -= 2) {
    if (right === 6) right = 5;
    for (let step = 0; step < size; step += 1) for (const x of [right, right - 1]) {
      const y = (right + 1 & 2) === 0 ? size - 1 - step : step;
      if (taken[y]![x] || at >= data.length * 8) continue;
      grid[y]![x] = (data[at >>> 3]! >>> 7 - (at & 7) & 1) === 1;
      at += 1;
    }
  }

  const apply = (mask: number) => { for (let y = 0; y < size; y += 1) for (let x = 0; x < size; x += 1) if (!taken[y]![x] && masks[mask]!(x, y)) grid[y]![x] = !grid[y]![x]; };
  let best = 0, least = Infinity;
  for (let mask = 0; mask < 8; mask += 1) {
    apply(mask); format(mask);
    const score = difficulty(grid);
    if (score < least) { least = score; best = mask; }
    apply(mask);
  }
  apply(best); format(best);
  return grid;
}
