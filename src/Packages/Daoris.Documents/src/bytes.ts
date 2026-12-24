/// Why a document could not be read: it is locked, or it is not what its name says.
export type Trouble = "locked" | "damaged" | "older";
export class Unreadable extends Error {
  readonly key: Trouble;
  constructor(key: Trouble) { super(key); this.key = key; }
}

const lengthBase = [3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258];
const lengthExtra = [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0];
const reachBase = [1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577];
const reachExtra = [0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13];
const order = [16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15];

// Every code of a tree under each of its endings, so one look finds the symbol and how many bits it took.
function codes(sizes: readonly number[]): Uint32Array {
  const most = Math.max(1, ...sizes), counts = new Array<number>(17).fill(0), next = new Array<number>(17).fill(0);
  for (const size of sizes) if (size) counts[size]!++;
  for (let i = 1, code = 0; i <= 15; i++) next[i] = code = (code + counts[i - 1]!) << 1;
  const found = new Uint32Array(1 << most);
  sizes.forEach((size, symbol) => {
    if (!size) return;
    let code = next[size]!++, back = 0;
    for (let i = 0; i < size; i++) { back = back << 1 | code & 1; code >>= 1; }
    for (let i = back; i < found.length; i += 1 << size) found[i] = symbol << 4 | size;
  });
  return found;
}
const plainLengths = codes(Array.from({ length: 288 }, (_, i) => i < 144 ? 8 : i < 256 ? 9 : i < 280 ? 7 : 8));
const plainReach = codes(new Array<number>(30).fill(5));
const ceiling = 512 << 20;

/// Unpacks raw deflate. It forgives what follows the end and gives what it has when the data stops early, because files in the wild do both.
export function inflate(data: Uint8Array, size = 0): Uint8Array {
  let out = new Uint8Array(Math.min(ceiling, size || Math.max(1024, data.length * 4))), to = 0, at = 0, held = 0, bits = 0;
  const need = (count: number) => { while (bits < count) { held |= (data[at++] ?? 0) << bits; bits += 8; } };
  const take = (count: number) => {
    if (!count) return 0;
    need(count);
    const value = held & (1 << count) - 1;
    held >>>= count; bits -= count;
    return value;
  };
  const read = (tree: Uint32Array) => {
    need(15);
    const entry = tree[held & tree.length - 1]!, count = entry & 15;
    if (!count) throw new Unreadable("damaged");
    held >>>= count; bits -= count;
    return entry >>> 4;
  };
  const room = (more: number) => {
    if (to + more <= out.length) return;
    if (to + more > ceiling) throw new Unreadable("damaged");
    const larger = new Uint8Array(Math.min(ceiling, Math.max(out.length * 2, to + more)));
    larger.set(out);
    out = larger;
  };
  for (let last = 0; !last && at <= data.length;) {
    last = take(1);
    const kind = take(2);
    if (kind === 3) throw new Unreadable("damaged");
    if (kind === 0) {
      at -= bits >> 3; held = bits = 0;
      const count = (data[at] ?? 0) | (data[at + 1] ?? 0) << 8, part = data.subarray(at + 4, at + 4 + count);
      room(part.length);
      out.set(part, to);
      to += part.length; at += 4 + count;
      continue;
    }
    let lengths = plainLengths, reach = plainReach;
    if (kind === 2) {
      const literal = take(5) + 257, distance = take(5) + 1, count = take(4) + 4, sizes = new Array<number>(19).fill(0);
      for (let i = 0; i < count; i++) sizes[order[i]!] = take(3);
      const tree = codes(sizes), all: number[] = [];
      while (all.length < literal + distance) {
        const symbol = read(tree);
        if (symbol < 16) all.push(symbol);
        else {
          const value = symbol === 16 ? all.at(-1) ?? 0 : 0;
          for (let left = symbol === 16 ? 3 + take(2) : symbol === 17 ? 3 + take(3) : 11 + take(7); left > 0; left--) all.push(value);
        }
      }
      lengths = codes(all.slice(0, literal));
      reach = codes(all.slice(literal, literal + distance));
    }
    while (at <= data.length + 4) {
      const symbol = read(lengths);
      if (symbol === 256) break;
      if (symbol < 256) { room(1); out[to++] = symbol; continue; }
      const count = lengthBase[symbol - 257]! + take(lengthExtra[symbol - 257]!), far = read(reach), back = reachBase[far]! + take(reachExtra[far]!);
      if (back > to) throw new Unreadable("damaged");
      room(count);
      for (let i = 0; i < count; i++, to++) out[to] = out[to - back]!;
    }
  }
  return out.subarray(0, to);
}

const utf8 = new TextDecoder("utf-8");
/// The words of a text file, by the mark it opens with, else as UTF-8.
export function decode(data: Uint8Array): string {
  if (data[0] === 0xff && data[1] === 0xfe) return new TextDecoder("utf-16le").decode(data);
  if (data[0] === 0xfe && data[1] === 0xff) return new TextDecoder("utf-16be").decode(data);
  return utf8.decode(data);
}
/// One character for each byte, for formats whose own grammar is in bytes.
export function latin(data: Uint8Array, from = 0, to = data.length): string {
  let text = "";
  for (let at = from; at < to; at += 8192) text += String.fromCharCode(...data.subarray(at, Math.min(to, at + 8192)));
  return text;
}
export const base64 = (data: Uint8Array) => btoa(latin(data));
export const unbase64 = (text: string) => Uint8Array.from(atob(text), char => char.charCodeAt(0));

const types: Record<string, string> = { png: "image/png", jpg: "image/jpeg", jpeg: "image/jpeg", gif: "image/gif", webp: "image/webp", bmp: "image/bmp", svg: "image/svg+xml", avif: "image/avif", ico: "image/x-icon" };
export const imageType = (name: string): string | undefined => types[name.split(".").at(-1)?.toLowerCase() ?? ""];
/// An address a picture can be drawn from, or nothing for a kind the window has no way to draw.
export function pictureOf(data: Uint8Array | undefined, name: string): string | undefined {
  const type = imageType(name);
  return data && type && `data:${type};base64,${base64(data)}`;
}

/// The packed folder most office documents are.
export class Archive {
  private entries = new Map<string, { at: number; packed: number; size: number; method: number }>();
  private data: Uint8Array;
  private view: DataView;
  constructor(data: Uint8Array) {
    this.data = data;
    const view = this.view = new DataView(data.buffer, data.byteOffset, data.byteLength);
    // An office file with a password, and every one from before 2007, is a different kind of container.
    if (data.length > 8 && view.getUint32(0) === 0xd0cf11e0) throw new Unreadable("older");
    let end = data.length - 22;
    while (end >= 0 && view.getUint32(end, true) !== 0x06054b50) end--;
    if (end < 0) throw new Unreadable("damaged");
    let at = view.getUint32(end + 16, true);
    for (let left = view.getUint16(end + 10, true); left > 0 && at + 46 <= data.length && view.getUint32(at, true) === 0x02014b50; left--) {
      const name = view.getUint16(at + 28, true), extra = view.getUint16(at + 30, true), note = view.getUint16(at + 32, true);
      if (view.getUint16(at + 8, true) & 1) throw new Unreadable("locked");
      this.entries.set(utf8.decode(data.subarray(at + 46, at + 46 + name)).replaceAll("\\", "/"), {
        method: view.getUint16(at + 10, true), packed: view.getUint32(at + 20, true), size: view.getUint32(at + 24, true), at: view.getUint32(at + 42, true) });
      at += 46 + name + extra + note;
    }
  }
  get names() { return [...this.entries.keys()]; }
  bytes(name: string): Uint8Array | undefined {
    const entry = this.entries.get(name.replace(/^\//, ""));
    if (!entry || entry.at + 30 > this.data.length) return;
    const from = entry.at + 30 + this.view.getUint16(entry.at + 26, true) + this.view.getUint16(entry.at + 28, true);
    const packed = this.data.subarray(from, from + entry.packed);
    return entry.method === 0 ? packed : entry.method === 8 ? inflate(packed, entry.size) : undefined;
  }
  text(name: string): string | undefined {
    const data = this.bytes(name);
    return data && decode(data).replace(/^\uFEFF/, "");
  }
  picture(name: string) { return pictureOf(this.bytes(name), name); }
}

const sums = Uint32Array.from({ length: 256 }, (_, i) => {
  let sum = i;
  for (let bit = 0; bit < 8; bit++) sum = sum & 1 ? 0xedb88320 ^ sum >>> 1 : sum >>> 1;
  return sum >>> 0;
});
export function checksum(data: Uint8Array): number {
  let sum = 0xffffffff;
  for (const byte of data) sum = sums[(sum ^ byte) & 255]! ^ sum >>> 8;
  return (sum ^ 0xffffffff) >>> 0;
}

async function deflate(data: Uint8Array): Promise<Uint8Array> {
  const packed = new Blob([data as BlobPart]).stream().pipeThrough(new CompressionStream("deflate-raw"));
  return new Uint8Array(await new Response(packed).arrayBuffer());
}

/// Packs files into one archive, in the order given: an e-book and an OpenDocument file are known by their first one.
export async function pack(files: readonly (readonly [string, string | Uint8Array])[]): Promise<Uint8Array> {
  const parts: Uint8Array[] = [], index: Uint8Array[] = [];
  let at = 0;
  for (const [name, content] of files) {
    const plain = typeof content === "string" ? new TextEncoder().encode(content) : content, title = new TextEncoder().encode(name);
    const smaller = plain.length > 64 && !imageType(name) ? await deflate(plain) : plain, method = smaller === plain ? 0 : 8;
    const shared = new DataView(new ArrayBuffer(26));
    // Names are UTF-8, and every file carries the same day so that the same words always give the same bytes.
    [20, 0x0800, method, 0, 0x5c21].forEach((value, i) => shared.setUint16(i * 2, value, true));
    shared.setUint32(10, checksum(plain), true);
    shared.setUint32(14, smaller.length, true);
    shared.setUint32(18, plain.length, true);
    shared.setUint16(22, title.length, true);
    const local = new Uint8Array(30 + title.length), entry = new Uint8Array(46 + title.length);
    local.set([0x50, 0x4b, 3, 4]); local.set(new Uint8Array(shared.buffer), 4); local.set(title, 30);
    entry.set([0x50, 0x4b, 1, 2, 20, 0]); entry.set(new Uint8Array(shared.buffer), 6); entry.set(title, 46);
    new DataView(entry.buffer).setUint32(42, at, true);
    parts.push(local, smaller);
    index.push(entry);
    at += local.length + smaller.length;
  }
  const end = new Uint8Array(22), view = new DataView(end.buffer), length = index.reduce((sum, { length }) => sum + length, 0);
  end.set([0x50, 0x4b, 5, 6]);
  view.setUint16(8, index.length, true); view.setUint16(10, index.length, true);
  view.setUint32(12, length, true); view.setUint32(16, at, true);
  const out = new Uint8Array(at + length + 22);
  let to = 0;
  for (const part of [...parts, ...index, end]) { out.set(part, to); to += part.length; }
  return out;
}
