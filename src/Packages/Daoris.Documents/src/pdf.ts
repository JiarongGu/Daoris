import { base64, inflate, latin, Unreadable } from "./bytes.ts";
import type { Item, Leaf, Missing, Paper } from "./paper.ts";

class Name { readonly name: string; constructor(name: string) { this.name = name; } }
class Ref { readonly id: number; constructor(id: number) { this.id = id; } }
class Word { readonly word: string; constructor(word: string) { this.word = word; } }
type Dict = { [key: string]: Value };
type Stream = { dict: Dict; from: number; to: number; data?: Uint8Array };
type Value = number | string | boolean | null | undefined | Name | Ref | Word | Value[] | Dict | Stream;
type Matrix = [number, number, number, number, number, number];

const isDict = (value: Value): value is Dict => typeof value === "object" && value !== null && !Array.isArray(value) && !(value instanceof Name) && !(value instanceof Ref) && !(value instanceof Word);
const isStream = (value: Value): value is Stream => isDict(value) && "dict" in value && "from" in value;
const space = /[\0\t\n\f\r ]/, end = /[\0\t\n\f\r ()<>[\]{}/%]/;

/// Reads the values a page description is written in. Strings keep one character for each byte.
class Reader {
  text: string; at: number;
  constructor(text: string, at = 0) { this.text = text; this.at = at; }
  skip() {
    for (; this.at < this.text.length; this.at++) {
      if (this.text[this.at] === "%") while (this.at < this.text.length && !/[\r\n]/.test(this.text[this.at]!)) this.at++;
      else if (!space.test(this.text[this.at]!)) return;
    }
  }
  /// The next value, or nothing at the end.
  next(): Value {
    this.skip();
    const { text } = this, char = text[this.at];
    if (char === undefined) return undefined;
    if (char === "/") {
      const from = ++this.at;
      while (this.at < text.length && !end.test(text[this.at]!)) this.at++;
      return new Name(text.slice(from, this.at).replace(/#([\da-f]{2})/gi, (_, hex) => String.fromCharCode(parseInt(hex, 16))));
    }
    if (char === "(") return this.string();
    if (char === "<" && text[this.at + 1] === "<") {
      this.at += 2;
      const dict: Dict = {};
      while (true) {
        this.skip();
        if (this.at >= text.length) return dict;
        if (text.startsWith(">>", this.at)) { this.at += 2; return dict; }
        const key = this.next(), value = this.value();
        if (key instanceof Name) dict[key.name] = value;
      }
    }
    if (char === "<") {
      const to = text.indexOf(">", this.at), hex = text.slice(this.at + 1, to < 0 ? undefined : to).replace(/[^\da-f]/gi, "");
      this.at = to < 0 ? text.length : to + 1;
      return (hex.length % 2 ? hex + "0" : hex).replace(/../g, pair => String.fromCharCode(parseInt(pair, 16)));
    }
    if (char === "[") {
      this.at++;
      const list: Value[] = [];
      while (true) {
        this.skip();
        if (this.at >= text.length) return list;
        if (text[this.at] === "]") { this.at++; return list; }
        list.push(this.value());
      }
    }
    if (end.test(char)) { this.at++; return new Word(char); }
    const from = this.at;
    while (this.at < text.length && !end.test(text[this.at]!)) this.at++;
    const word = text.slice(from, this.at);
    if (/^[+-]*\d*\.?\d*(?:-\d*)?$/.test(word) && /\d/.test(word)) return parseFloat(word.replace(/^[+-]*(?=[+-])/, "")) || 0;
    return word === "true" ? true : word === "false" ? false : word === "null" ? null : new Word(word);
  }
  /// The next value where a number may be the start of a reference to another.
  value(): Value {
    const value = this.next();
    if (typeof value !== "number") return value;
    const match = /^\s+\d+\s+R(?![\w])/.exec(this.text.slice(this.at, this.at + 24));
    if (!match) return value;
    this.at += match[0].length;
    return new Ref(value);
  }
  private string() {
    let out = "", depth = 0;
    for (; this.at < this.text.length; this.at++) {
      const char = this.text[this.at]!;
      if (char === "(") { if (depth++) out += char; }
      else if (char === ")") { if (!--depth) { this.at++; break; } out += char; }
      else if (char === "\\") {
        const next = this.text[++this.at]!, digits = /^[0-7]{1,3}/.exec(this.text.slice(this.at, this.at + 3))?.[0];
        if (digits) { out += String.fromCharCode(parseInt(digits, 8) & 255); this.at += digits.length - 1; }
        else if (next === "\r") { if (this.text[this.at + 1] === "\n") this.at++; }
        else if (next !== "\n") out += ({ n: "\n", r: "\r", t: "\t", b: "\b", f: "\f" })[next] ?? next;
      }
      else out += char;
    }
    return out;
  }
}

function lzw(data: Uint8Array): Uint8Array {
  const out: number[] = [];
  let table: number[][] = [], wide = 9, held = 0, bits = 0, before: number[] | undefined;
  const clear = () => { table = Array.from({ length: 258 }, (_, i) => i < 256 ? [i] : []); wide = 9; before = undefined; };
  clear();
  for (const byte of data) {
    held = held << 8 | byte; bits += 8;
    if (bits < wide) continue;
    const code = held >>> bits - wide & (1 << wide) - 1;
    bits -= wide; held &= (1 << bits) - 1;
    if (code === 256) { clear(); continue; }
    if (code === 257) break;
    const entry: number[] | undefined = table[code] ?? (before && [...before, before[0]!]);
    if (!entry) break;
    for (const value of entry) out.push(value);
    if (before) table.push([...before, entry[0]!]);
    before = entry;
    if (table.length >= (1 << wide) - 1 && wide < 12) wide++;
  }
  return Uint8Array.from(out);
}

function ascii85(text: string): Uint8Array {
  const out: number[] = [];
  let group: number[] = [];
  const flush = (count: number) => {
    while (group.length < 5) group.push(84);
    const value = group.reduce((sum, digit) => sum * 85 + digit, 0);
    for (let i = 0; i < count; i++) out.push(Math.floor(value / 256 ** (3 - i)) & 255);
    group = [];
  };
  for (const char of text) {
    if (char === "~") break;
    if (char === "z" && !group.length) out.push(0, 0, 0, 0);
    else if (char >= "!" && char <= "u") { group.push(char.charCodeAt(0) - 33); if (group.length === 5) flush(4); }
  }
  if (group.length > 1) flush(group.length - 1);
  return Uint8Array.from(out);
}

/// Undoes the step that wrote each row as its difference from the one before.
function predicted(data: Uint8Array, kind: number, colors: number, depth: number, columns: number): Uint8Array {
  if (kind < 2) return data;
  const step = Math.max(1, colors * depth >> 3), wide = Math.ceil(colors * depth * columns / 8);
  if (kind === 2) {
    const out = data.slice();
    if (depth === 8) for (let i = 0; i < out.length; i++) if (i % wide >= step) out[i]! += out[i - step]!;
    return out;
  }
  const rows = Math.ceil(data.length / (wide + 1)), out = new Uint8Array(rows * wide);
  for (let row = 0; row < rows; row++) {
    const mode = data[row * (wide + 1)]!, from = row * (wide + 1) + 1, to = row * wide;
    for (let i = 0; i < wide; i++) {
      const left = i >= step ? out[to + i - step]! : 0, up = row ? out[to + i - wide]! : 0, corner = row && i >= step ? out[to + i - wide - step]! : 0;
      const guess = left + up - corner, a = Math.abs(guess - left), b = Math.abs(guess - up), c = Math.abs(guess - corner);
      out[to + i] = (data[from + i] ?? 0) + [0, left, up, left + up >> 1, a <= b && a <= c ? left : b <= c ? up : corner][mode]!;
    }
  }
  return out;
}

class File {
  private objects = new Map<number, { at: number } | { value: Value }>();
  readonly trailer: Dict = {};
  private data: Uint8Array;
  private text: string;
  constructor(data: Uint8Array) {
    this.data = data;
    const text = this.text = latin(data);
    if (text.lastIndexOf("%PDF-", 1024) < 0) throw new Unreadable("damaged");
    // Every object says its own number where it stands, so the file is read by them and a broken index costs nothing. A later one replaces an earlier.
    const packed: Stream[] = [];
    for (const match of text.matchAll(/(?<!\d)(\d{1,10})\s+\d{1,5}\s+obj(?![a-z])|\btrailer\s*(?=<<)/g)) {
      const at = match.index + match[0].length;
      if (!match[1]) { const value = new Reader(text, at).value(); if (isDict(value)) this.adopt(value); continue; }
      this.objects.set(Number(match[1]), { at });
      const near = text.slice(at, at + 400);
      if (/\/Type\s*\/(ObjStm|XRef)/.test(near)) {
        const value = this.read(at);
        if (!isStream(value)) continue;
        if ((value.dict.Type as Name)?.name === "XRef") this.adopt(value.dict);
        else packed.push(value);
      }
    }
    if (this.trailer.Encrypt) throw new Unreadable("locked");
    for (const stream of packed) {
      const body = latin(this.bytes(stream)), head = new Reader(body), first = Number(this.get(stream.dict.First)) || 0;
      const places = Array.from({ length: Number(this.get(stream.dict.N)) || 0 }, () => [Number(head.next()), Number(head.next())] as const);
      for (const [id, at] of places) {
        const known = this.objects.get(id);
        if (!known || !("at" in known) || known.at < stream.from) this.objects.set(id, { value: new Reader(body, first + at).value() });
      }
    }
  }
  private adopt(dict: Dict) { for (const key of ["Root", "Info", "Encrypt"]) if (dict[key]) this.trailer[key] = dict[key]; }
  private read(at: number): Value {
    const reader = new Reader(this.text, at), value = reader.value();
    reader.skip();
    if (!isDict(value) || !this.text.startsWith("stream", reader.at)) return value;
    let from = reader.at + 6;
    if (this.text[from] === "\r") from++;
    if (this.text[from] === "\n") from++;
    const said = value.Length instanceof Ref ? undefined : Number(value.Length);
    let to = said === undefined ? -1 : from + said;
    if (to < 0 || !/^\s*endstream/.test(this.text.slice(to, to + 20))) to = this.text.indexOf("endstream", from);
    return { dict: value, from, to: to < 0 ? this.text.length : to };
  }
  get(value: Value): Value {
    for (let left = 20; value instanceof Ref && left > 0; left--) {
      const found = this.objects.get(value.id);
      if (!found) return undefined;
      if ("at" in found) { const read = this.read(found.at); this.objects.set(value.id, { value: read }); value = read; }
      else value = found.value;
    }
    return value;
  }
  dict(value: Value): Dict { const found = this.get(value); return isStream(found) ? found.dict : isDict(found) ? found : {}; }
  list(value: Value): Value[] { const found = this.get(value); return Array.isArray(found) ? found.map(item => this.get(item)) : []; }
  name(value: Value) { const found = this.get(value); return found instanceof Name ? found.name : undefined; }
  numbers(value: Value) { return this.list(value).map(Number); }
  filters({ dict }: Stream): string[] { const filter = this.get(dict.Filter ?? dict.F); return (Array.isArray(filter) ? filter : filter ? [filter] : []).map(item => this.name(item) ?? ""); }
  /// A stream's bytes, unpacked as far as a picture's own format, which is left for the window to draw.
  bytes(stream: Stream): Uint8Array {
    let data = stream.data ?? this.data.subarray(stream.from, stream.to);
    const settings = this.get(stream.dict.DecodeParms ?? stream.dict.DP);
    for (const [i, filter] of this.filters(stream).entries()) {
      const set = this.dict(Array.isArray(settings) ? settings[i] : settings);
      if (filter === "FlateDecode" || filter === "Fl") { try { data = inflate(data.subarray(2)); } catch { data = new Uint8Array(); } }
      else if (filter === "LZWDecode" || filter === "LZW") data = lzw(data);
      else if (filter === "ASCII85Decode" || filter === "A85") data = ascii85(latin(data));
      else if (filter === "ASCIIHexDecode" || filter === "AHx") data = Uint8Array.from(latin(data).replace(/>[^]*|[^\da-f]/gi, "").match(/..?/g) ?? [], pair => parseInt(pair.padEnd(2, "0"), 16));
      else if (filter === "RunLengthDecode" || filter === "RL") {
        const out: number[] = [];
        for (let at = 0; at < data.length && data[at] !== 128;) {
          const count = data[at++]!;
          if (count < 128) { out.push(...data.subarray(at, at + count + 1)); at += count + 1; }
          else { for (let n = 257 - count; n > 0; n--) out.push(data[at]!); at++; }
        }
        data = Uint8Array.from(out);
      }
      else break;
      if (set.Predictor) data = predicted(data, Number(this.get(set.Predictor)), Number(this.get(set.Colors) ?? 1), Number(this.get(set.BitsPerComponent) ?? 8), Number(this.get(set.Columns) ?? 1));
    }
    return data;
  }
  *all(): Iterable<Value> { for (const id of this.objects.keys()) yield this.get(new Ref(id)); }
}

const times = (a: Matrix, b: Matrix): Matrix => [a[0] * b[0] + a[1] * b[2], a[0] * b[1] + a[1] * b[3], a[2] * b[0] + a[3] * b[2], a[2] * b[1] + a[3] * b[3], a[4] * b[0] + a[5] * b[2] + b[4], a[4] * b[1] + a[5] * b[3] + b[5]];
const glyphs: Record<string, string> = Object.fromEntries("space: |exclam:!|quotedbl:\"|numbersign:#|dollar:$|percent:%|ampersand:&|quotesingle:'|parenleft:(|parenright:)|asterisk:*|plus:+|comma:,|hyphen:-|period:.|slash:/|zero:0|one:1|two:2|three:3|four:4|five:5|six:6|seven:7|eight:8|nine:9|colon::|semicolon:;|less:<|equal:=|greater:>|question:?|at:@|bracketleft:[|backslash:\\|bracketright:]|underscore:_|grave:`|braceleft:{|braceright:}|asciitilde:~|quoteleft:‘|quoteright:’|quotedblleft:“|quotedblright:”|endash:–|emdash:—|bullet:•|ellipsis:…|fi:fi|fl:fl|ff:ff|ffi:ffi|ffl:ffl|copyright:©|registered:®|trademark:™|degree:°|section:§|paragraph:¶|multiply:×|divide:÷|minus:−|plusminus:±|periodcentered:·|eacute:é|egrave:è|agrave:à|aacute:á|ccedilla:ç|udieresis:ü|odieresis:ö|adieresis:ä|germandbls:ß|ntilde:ñ|Euro:€|sterling:£|yen:¥|guillemotleft:«|guillemotright:»|dagger:†".split("|").map(pair => { const at = pair.indexOf(":", 1); return [pair.slice(0, at), pair.slice(at + 1)]; }));
const glyph = (name: string) => glyphs[name] ?? (/^[A-Za-z]$/.test(name) ? name : /^uni([\dA-F]{4})/.test(name) ? String.fromCharCode(parseInt(name.slice(3, 7), 16)) : /^u[\dA-F]{4,6}$/.test(name) ? String.fromCodePoint(parseInt(name.slice(1), 16)) : undefined);
const wide = (text: string) => { let out = ""; for (let i = 0; i + 1 < text.length; i += 2) out += String.fromCharCode(text.charCodeAt(i) << 8 | text.charCodeAt(i + 1)); return out; };

type Font = { split: (text: string) => { text: string; width: number; space: boolean }[]; strong: boolean; slant: boolean; fixed: boolean };

/// The table a font carries from its codes to letters.
function mapping(text: string): { map: Map<string, string> } {
  const map = new Map<string, string>(), hex = (value: number, size: number) => { let out = ""; for (let i = size - 1; i >= 0; i--) out += String.fromCharCode(value / 256 ** i & 255); return out; };
  const code = (text: string) => [...text].reduce((sum, char) => sum * 256 + char.charCodeAt(0), 0);
  for (const [, body] of text.matchAll(/beginbfchar([^]*?)endbfchar/g)) {
    const reader = new Reader(body!);
    for (let from = reader.next(); typeof from === "string"; from = reader.next()) { const to = reader.next(); if (typeof to === "string") map.set(from, wide(to)); }
  }
  for (const [, body] of text.matchAll(/beginbfrange([^]*?)endbfrange/g)) {
    const reader = new Reader(body!);
    for (let from = reader.next(); typeof from === "string"; from = reader.next()) {
      const last = reader.next(), to = reader.next();
      if (typeof last !== "string") break;
      for (let at = code(from), n = 0; at <= code(last) && n < 65536; at++, n++) {
        const one = Array.isArray(to) ? to[n] : to;
        if (typeof one !== "string") continue;
        const said = wide(one);
        map.set(hex(at, from.length), Array.isArray(to) ? said : said.slice(0, -1) + String.fromCharCode(said.charCodeAt(said.length - 1) + n));
      }
    }
  }
  return { map };
}

function fontOf(file: File, dict: Dict, missing: Set<Missing>): Font {
  const base = (file.name(dict.BaseFont) ?? "").replace(/^[A-Z]{6}\+/, ""), kind = file.name(dict.Subtype), unicode = file.get(dict.ToUnicode);
  const { map } = isStream(unicode) ? mapping(latin(file.bytes(unicode))) : { map: new Map<string, string>() };
  const shape = { strong: /bold|black|heavy|semibold|,b/i.test(base), slant: /italic|oblique/i.test(base), fixed: /courier|mono|consol/i.test(base) };
  if (kind === "Type0") {
    const inner = file.dict(file.list(dict.DescendantFonts)[0]), encoding = file.name(dict.Encoding) ?? "", widths = new Map<number, number>(), usual = Number(file.get(inner.DW) ?? 1000), list = file.list(inner.W);
    for (let i = 0; i < list.length;) {
      const from = Number(list[i]), next = list[i + 1];
      if (Array.isArray(next)) { next.forEach((width, n) => widths.set(from + n, Number(file.get(width)))); i += 2; }
      else { for (let at = from; at <= Number(next) && at - from < 65536; at++) widths.set(at, Number(list[i + 2])); i += 3; }
    }
    const legacy = /^GBK|^GB/.test(encoding) && !/^UniGB/.test(encoding) ? "gbk" : /RKSJ/.test(encoding) ? "shift_jis" : /^B5|^ETen/.test(encoding) ? "big5" : /^KSC/.test(encoding) ? "euc-kr" : undefined;
    const decoder = legacy ? new TextDecoder(legacy) : undefined;
    if (!map.size && !/^Uni/.test(encoding) && !decoder) missing.add("font");
    return { ...shape, split: text => {
      const found: ReturnType<Font["split"]> = [];
      for (let i = 0; i < text.length;) {
        const size = decoder && text.charCodeAt(i) < 0x81 ? 1 : 2, code = text.slice(i, i + size), value = size === 1 ? code.charCodeAt(0) : code.charCodeAt(0) << 8 | code.charCodeAt(1);
        i += size;
        found.push({ text: map.get(code) ?? (decoder ? decoder.decode(Uint8Array.from(code, char => char.charCodeAt(0))) : /^Uni/.test(encoding) ? wide(code) : ""), width: widths.get(value) ?? (size === 1 ? 500 : usual), space: false });
      }
      return found;
    } };
  }
  const encoding = file.get(dict.Encoding), named = encoding instanceof Name ? encoding.name : file.name(file.dict(encoding).BaseEncoding), codes = new TextDecoder(named === "MacRomanEncoding" ? "macintosh" : "windows-1252");
  const table = Array.from({ length: 256 }, (_, i) => codes.decode(Uint8Array.of(i)));
  let at = 0;
  for (const item of file.list(file.dict(encoding).Differences)) {
    if (typeof item === "number") at = item;
    else if (item instanceof Name) table[at++] = glyph(item.name) ?? "";
  }
  const first = Number(file.get(dict.FirstChar) ?? 0), widths = file.numbers(dict.Widths), scale = kind === "Type3" ? (file.numbers(dict.FontMatrix)[0] ?? 0.001) * 1000 : 1;
  const guess = (char: string) => shape.fixed ? 600 : /[ijlI.,:;'|! ]/.test(char) ? 278 : /[mwMW@]/.test(char) ? 850 : /[A-Z]/.test(char) ? 680 : 540;
  return { ...shape, split: text => [...text].map(char => {
    const code = char.charCodeAt(0), said = map.get(char) ?? table[code] ?? "";
    return { text: said, width: (widths[code - first] ?? guess(said)) * scale, space: code === 32 };
  }) };
}

const tint = (parts: number[]) => "#" + parts.map(part => Math.round(Math.min(1, Math.max(0, part || 0)) * 255).toString(16).padStart(2, "0")).join("");
function colorOf(parts: number[]): string {
  if (parts.length === 4) { const [c, m, y, k] = parts as Matrix; return tint([(1 - c) * (1 - k), (1 - m) * (1 - k), (1 - y) * (1 - k)]); }
  return parts.length === 3 ? tint(parts) : tint([parts[0]!, parts[0]!, parts[0]!]);
}

/// Dots as a bitmap file, which every browser draws and which needs no packing.
function bitmap(width: number, height: number, dot: (at: number) => [number, number, number, number]): string {
  const data = new Uint8Array(122 + width * height * 4), view = new DataView(data.buffer);
  data.set([0x42, 0x4d]);
  ([[2, data.length], [10, 122], [14, 108], [18, width], [22, -height], [30, 3], [34, width * height * 4], [54, 0xff0000], [58, 0xff00], [62, 0xff], [66, 0xff000000], [70, 0x73524742]] as const).forEach(([at, value]) => view.setInt32(at, value, true));
  view.setUint16(26, 1, true); view.setUint16(28, 32, true);
  for (let i = 0; i < width * height; i++) { const [r, g, b, a] = dot(i); data.set([b, g, r, a], 122 + i * 4); }
  return "data:image/bmp;base64," + base64(data);
}

function pictureOf(file: File, stream: Stream, fill: string): string | undefined {
  const { dict } = stream, last = file.filters(stream).at(-1), data = file.bytes(stream);
  if (last === "DCTDecode" || last === "DCT") return "data:image/jpeg;base64," + base64(data);
  if (last && /JPX|CCITT|JBIG2|CCF/.test(last)) return;
  const width = Number(file.get(dict.Width ?? dict.W)), height = Number(file.get(dict.Height ?? dict.H)), mask = file.get(dict.ImageMask ?? dict.IM) === true, depth = mask ? 1 : Number(file.get(dict.BitsPerComponent ?? dict.BPC) ?? 8);
  if (!(width * height > 0) || width * height > 24_000_000 || depth > 8) return;
  let space = file.get(dict.ColorSpace ?? dict.CS), palette: Uint8Array | undefined, count = 1;
  const countOf = (value: Value): number => {
    const name = file.name(Array.isArray(value) ? value[0] : value);
    return name === "ICCBased" ? Number(file.get(file.dict((value as Value[])[1]).N) ?? 3) : /RGB$|^Lab$/.test(name ?? "") ? 3 : /CMYK$/.test(name ?? "") ? 4 : 1;
  };
  if (Array.isArray(space) && /^(Indexed|I)$/.test(file.name(space[0]) ?? "")) {
    const table = file.get(space[3]);
    palette = isStream(table) ? file.bytes(table) : Uint8Array.from(String(table ?? ""), char => char.charCodeAt(0));
    count = countOf(file.get(space[1]));
    space = undefined;
  }
  const parts = palette ? 1 : mask ? 1 : countOf(space), row = Math.ceil(width * parts * depth / 8), top = (1 << depth) - 1, turned = file.numbers(dict.Decode ?? dict.D)[0] === 1;
  const sample = (at: number, part: number) => { const n = (at % width) * parts + part, bit = n * depth; return (data[Math.floor(at / width) * row + (bit >> 3)] ?? 0) >> 8 - depth - (bit & 7) & top; };
  const soft = file.get(dict.SMask), veil = isStream(soft) && Number(file.get(soft.dict.BitsPerComponent)) === 8 && !file.filters(soft).includes("DCTDecode") ? { data: file.bytes(soft), width: Number(file.get(soft.dict.Width)), height: Number(file.get(soft.dict.Height)) } : undefined;
  const alpha = (at: number) => veil ? veil.data[Math.floor(Math.floor(at / width) * veil.height / height) * veil.width + Math.floor(at % width * veil.width / width)] ?? 255 : 255;
  const ink = [1, 3, 5].map(at => parseInt(fill.slice(at, at + 2), 16)) as [number, number, number];
  const seen = (values: number[]): [number, number, number] => { const color = colorOf(values); return [1, 3, 5].map(at => parseInt(color.slice(at, at + 2), 16)) as [number, number, number]; };
  return bitmap(width, height, at => {
    if (mask) return [...ink, (sample(at, 0) === 0) !== turned ? 255 : 0];
    if (palette) { const from = sample(at, 0) * count; return [...(count === 3 ? [palette[from] ?? 0, palette[from + 1] ?? 0, palette[from + 2] ?? 0] as [number, number, number] : seen(Array.from({ length: count }, (_, i) => (palette[from + i] ?? 0) / 255))), alpha(at)]; }
    if (parts === 3 && depth === 8) { const from = at * 3; return [data[from] ?? 0, data[from + 1] ?? 0, data[from + 2] ?? 0, alpha(at)]; }
    return [...seen(Array.from({ length: parts }, (_, i) => turned ? 1 - sample(at, i) / top : sample(at, i) / top)), alpha(at)];
  });
}

type State = { at: Matrix; fill: string; edge: string; line: number; font?: Font; size: number; gap: number; word: number; stretch: number; lead: number; rise: number; mode: number };

function draw(file: File, body: string, resources: Dict, state: State, items: Item[], missing: Set<Missing>, depth = 0) {
  const reader = new Reader(body), stack: State[] = [], fonts = new Map<string, Font>(), args: Value[] = [];
  let text: Matrix = [1, 0, 0, 1, 0, 0], line = text, path = "", x = 0, y = 0;
  const point = (px: number, py: number) => { const [a, b, c, d, e, f] = state.at; return `${(a * px + c * py + e).toFixed(2)} ${(b * px + d * py + f).toFixed(2)}`; };
  const paint = (fill: boolean, edge: boolean, hollow = false) => {
    if (path && (fill || edge)) items.push({ kind: "path", d: path, fill: fill ? state.fill : undefined, edge: edge ? state.edge : undefined, hollow, width: edge ? Math.max(0.3, state.line * Math.sqrt(Math.abs(state.at[0] * state.at[3] - state.at[1] * state.at[2]))) : undefined });
    path = "";
  };
  const show = (said: string) => {
    if (!state.font) return;
    const from = times(text, state.at), scale = Math.hypot(from[2], from[3]), start = times([1, 0, 0, 1, 0, state.rise], from);
    let words = "", gone = 0;
    for (const { text, width, space } of state.font.split(said)) { words += text; gone += (width / 1000 * state.size + state.gap + (space ? state.word : 0)) * state.stretch; }
    text = times([1, 0, 0, 1, gone, 0], text);
    const across = Math.hypot(from[0], from[1]);
    if (words && state.mode !== 7) items.push({ kind: "words", x: start[4], y: start[5], size: Math.abs(state.size) * scale, width: gone * across, text: words, turn: Math.round(Math.atan2(from[1], from[0]) * 1800 / Math.PI) / 10 || undefined,
      // Words drawn unseen lie over a scanned page so that they can be found and copied.
      color: state.mode === 3 ? "none" : state.fill, strong: state.font.strong || undefined, slant: state.font.slant || undefined, fixed: state.font.fixed || undefined });
  };
  const picture = (stream: Stream) => {
    const src = pictureOf(file, stream, state.fill);
    if (src) items.push({ kind: "picture", at: times([1, 0, 0, -1, 0, 1], state.at), src }); else missing.add("picture");
  };
  for (let count = 0; count < 2_000_000; count++) {
    const value = reader.next();
    if (value === undefined) break;
    if (!(value instanceof Word)) { args.push(value); continue; }
    const n = args.map(Number), [a = 0, b = 0, c = 0, d = 0, e = 0, f = 0] = n;
    switch (value.word) {
      case "q": stack.push({ ...state }); break;
      case "Q": state = stack.pop() ?? state; break;
      case "cm": state.at = times([a, b, c, d, e, f], state.at); break;
      case "w": state.line = a; break;
      case "m": path += `M${point(a, b)}`; [x, y] = [a, b]; break;
      case "l": path += `L${point(a, b)}`; [x, y] = [a, b]; break;
      case "c": path += `C${point(a, b)} ${point(c, d)} ${point(e, f)}`; [x, y] = [e, f]; break;
      case "v": path += `C${point(x, y)} ${point(a, b)} ${point(c, d)}`; [x, y] = [c, d]; break;
      case "y": path += `C${point(a, b)} ${point(c, d)} ${point(c, d)}`; [x, y] = [c, d]; break;
      case "h": path += "Z"; break;
      case "re": path += `M${point(a, b)}L${point(a + c, b)}L${point(a + c, b + d)}L${point(a, b + d)}Z`; break;
      case "S": paint(false, true); break;
      case "s": path += "Z"; paint(false, true); break;
      case "f": case "F": paint(true, false); break;
      case "f*": paint(true, false, true); break;
      case "B": paint(true, true); break;
      case "B*": paint(true, true, true); break;
      case "b": path += "Z"; paint(true, true); break;
      case "b*": path += "Z"; paint(true, true, true); break;
      case "n": path = ""; break;
      case "g": case "rg": case "k": state.fill = colorOf(n); break;
      case "G": case "RG": case "K": state.edge = colorOf(n); break;
      case "cs": state.fill = "#000000"; break;
      case "CS": state.edge = "#000000"; break;
      // A separate ink is given as how much of it there is, so none of it is white.
      case "sc": case "scn": if (n.length && !args.some(arg => arg instanceof Name)) state.fill = n.length === 1 ? tint([1 - a, 1 - a, 1 - a]) : colorOf(n); else missing.add("shading"); break;
      case "SC": case "SCN": if (n.length && !args.some(arg => arg instanceof Name)) state.edge = n.length === 1 ? tint([1 - a, 1 - a, 1 - a]) : colorOf(n); break;
      case "sh": missing.add("shading"); break;
      case "BT": text = line = [1, 0, 0, 1, 0, 0]; break;
      case "Tf": {
        const name = args[0] instanceof Name ? args[0].name : "";
        if (!fonts.has(name)) fonts.set(name, fontOf(file, file.dict(file.dict(resources.Font)[name]), missing));
        state.font = fonts.get(name); state.size = b; break;
      }
      case "Tc": state.gap = a; break;
      case "Tw": state.word = a; break;
      case "Tz": state.stretch = a / 100; break;
      case "TL": state.lead = a; break;
      case "Ts": state.rise = a; break;
      case "Tr": state.mode = a; break;
      case "Td": text = line = times([1, 0, 0, 1, a, b], line); break;
      case "TD": state.lead = -b; text = line = times([1, 0, 0, 1, a, b], line); break;
      case "Tm": text = line = [a, b, c, d, e, f]; break;
      case "T*": text = line = times([1, 0, 0, 1, 0, -state.lead], line); break;
      case "Tj": show(String(args[0] ?? "")); break;
      case "'": case '"': if (value.word === '"') { state.word = a; state.gap = b; } text = line = times([1, 0, 0, 1, 0, -state.lead], line); show(String(args.at(-1) ?? "")); break;
      case "TJ": for (const part of Array.isArray(args[0]) ? args[0] : []) {
        if (typeof part === "string") show(part);
        else text = times([1, 0, 0, 1, -Number(part) / 1000 * state.size * state.stretch, 0], text);
      } break;
      case "Do": {
        const found = file.get(file.dict(resources.XObject)[args[0] instanceof Name ? args[0].name : ""]);
        if (!isStream(found)) break;
        if (file.name(found.dict.Subtype) === "Image") picture(found);
        else if (depth < 12) {
          const matrix = file.numbers(found.dict.Matrix);
          draw(file, latin(file.bytes(found)), found.dict.Resources ? file.dict(found.dict.Resources) : resources, { ...state, at: matrix.length === 6 ? times(matrix as Matrix, state.at) : state.at }, items, missing, depth + 1);
        }
        break;
      }
      case "BI": {
        const dict: Dict = {};
        for (let key = reader.next(); key instanceof Name; key = reader.next()) dict[key.name] = reader.next();
        const from = reader.at + 1, rest = /\sEI(?=\s|$)/g;
        rest.lastIndex = from;
        const to = rest.exec(reader.text)?.index ?? reader.text.length;
        picture({ dict, from: 0, to: 0, data: Uint8Array.from(reader.text.slice(from, to), char => char.charCodeAt(0)) });
        reader.at = to + 3;
        break;
      }
    }
    args.length = 0;
  }
}

const cjk = /[\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}　-〿＀-￯]/u;
/// A page's words in the order they are read: pieces on one line joined, a wide gap kept as one, and a paragraph parted from the next by its space.
export function lined(items: readonly Item[]): string {
  const pieces = items.filter(item => item.kind === "words"), lines: { y: number; size: number; parts: typeof pieces }[] = [];
  for (const piece of pieces) {
    const line = lines.findLast(({ y, size }) => Math.abs(y - piece.y) < Math.max(size, piece.size) * 0.4);
    if (line) { line.parts.push(piece); line.size = Math.max(line.size, piece.size); } else lines.push({ y: piece.y, size: piece.size, parts: [piece] });
  }
  lines.sort((a, b) => a.y - b.y);
  let text = "", before: { y: number; size: number } | undefined;
  for (const { y, size, parts } of lines) {
    parts.sort((a, b) => a.x - b.x);
    let line = "", edge: number | undefined;
    for (const { x, width, text } of parts) {
      const gap = edge === undefined ? 0 : x - edge;
      line += (gap > size * 1.6 ? "\t" : gap > size * 0.18 && !(cjk.test(line.at(-1) ?? "") && cjk.test(text[0] ?? "")) && !/\s$/.test(line) ? " " : "") + text;
      edge = x + width;
    }
    if (!line.trim()) continue;
    text += (before ? y - before.y > Math.max(size, before.size) * 1.9 ? "\n\n" : "\n" : "") + line.trimEnd();
    before = { y, size };
  }
  return text;
}

/// A PDF: its pages with their words, lines and pictures where they stand, drawn with this computer's own faces.
export function pdf(data: Uint8Array): Paper {
  const file = new File(data), missing = new Set<Missing>(), leaves: Leaf[] = [], seen = new Set<Value>();
  const visit = (value: Value, above: Dict) => {
    const node = file.get(value);
    if (!isDict(node) || seen.has(node)) return;
    seen.add(node);
    const own: Dict = { ...above };
    for (const key of ["MediaBox", "CropBox", "Resources", "Rotate"]) if (node[key] !== undefined) own[key] = node[key];
    if (node.Kids) { for (const kid of file.get(node.Kids) as Value[] ?? []) visit(kid, own); return; }
    const box = file.numbers(own.CropBox ?? own.MediaBox), [a = 0, b = 0, c = 612, d = 792] = box.length === 4 ? box : [], left = Math.min(a, c), low = Math.min(b, d), width = Math.abs(c - a) || 612, height = Math.abs(d - b) || 792;
    const turn = ((Number(file.get(own.Rotate) ?? 0) % 360) + 360) % 360, items: Item[] = [], contents = file.get(node.Contents);
    // The page counts up from its foot and the window down from its top.
    const at: Matrix = turn === 90 ? [0, 1, 1, 0, -low, -left] : turn === 180 ? [-1, 0, 0, 1, left + width, -low] : turn === 270 ? [0, -1, -1, 0, low + height, left + width] : [1, 0, 0, -1, -left, low + height];
    const body = (Array.isArray(contents) ? contents : [contents]).map(part => file.get(part)).filter(isStream).map(part => latin(file.bytes(part))).join("\n");
    draw(file, body, file.dict(own.Resources), { at, fill: "#000000", edge: "#000000", line: 1, size: 1, gap: 0, word: 0, stretch: 1, lead: 0, rise: 0, mode: 0 }, items, missing);
    leaves.push({ width: turn % 180 ? height : width, height: turn % 180 ? width : height, items, text: lined(items), fill: "#ffffff" });
  };
  visit(file.dict(file.trailer.Root).Pages, {});
  if (!leaves.length) for (const value of file.all()) if (isDict(value) && !isStream(value) && file.name(value.Type) === "Page") visit(value, {});
  if (!leaves.length) throw new Unreadable("damaged");
  const info = file.dict(file.trailer.Info), said = (value: Value) => { const text = file.get(value); return typeof text === "string" && text ? text.startsWith("\u00fe\u00ff") ? wide(text.slice(2)) : text : undefined; };
  return { leaves, missing: [...missing], title: said(info.Title), author: said(info.Author) };
}
