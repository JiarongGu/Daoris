/* 按几个字找东西：全角半角、大小写、拼音首字母。打分和取舍由各处自己定。 */

export type TextRange = [start: number, end: number];

/** 逐字折成同一种写法，长度不变，命中的位置才能对回原文。折了会变长的字保持原样。 */
export function fold(text: string): string {
  let out = "";
  for (let at = 0; at < text.length; at += 1) {
    const unit = text[at]!;
    const code = text.charCodeAt(at);
    if (code < 128) { out += code >= 65 && code <= 90 ? unit.toLowerCase() : unit; continue; }
    // 常用汉字和代理对没有别的写法，不必逐个去问。
    const next = (code >= 0x3400 && code <= 0x9fff) || (code >= 0xd800 && code <= 0xdfff) ? unit : unit.normalize("NFKC").toLowerCase();
    out += next.length === 1 ? next : unit;
  }
  return out;
}

/* 每个字母在拼音顺序里的第一个字。浏览器自带的中文排序会把别的字排在它们之间，不必带字典。 */
const letters = "abcdefghjklmnopqrstwxyz";
const firsts = "阿八嚓哒妸发旮哈讥咔垃痳拏噢妑七呥扨它穵夕丫帀";
const known = new Map<string, string>();
let collator: Intl.Collator | null | undefined;

function pinyinOrder(): Intl.Collator | null {
  if (collator !== undefined) return collator;
  try {
    const made = new Intl.Collator("zh-Hans-CN-u-co-pinyin");
    // 有的环境没带中文数据，排出来不是拼音顺序，宁可不猜。
    collator = made.compare("八", "阿") > 0 && made.compare("帀", "丫") > 0 && made.compare("中", "北") > 0 ? made : null;
  } catch { collator = null; }
  return collator;
}

/** 汉字读音的首字母，其余字符折一下原样返回。多音字以常用读音为准。 */
export function initialOf(char: string): string {
  if (!/^[\u4e00-\u9fff]$/.test(char)) return fold(char);
  const kept = known.get(char);
  if (kept) return kept;
  const order = pinyinOrder();
  if (!order) return char;
  let low = 0;
  let high = firsts.length - 1;
  while (low < high) {
    const middle = (low + high + 1) >> 1;
    if (order.compare(firsts[middle]!, char) <= 0) low = middle; else high = middle - 1;
  }
  const letter = letters[low]!;
  known.set(char, letter);
  return letter;
}

/** 把每个汉字换成读音首字母，长度与原文相同。 */
export const pinyinInitials = (text: string): string => fold(text).replace(/[\u4e00-\u9fff]/g, initialOf);

/** 排好并接上相连、重叠的区段。 */
export function joinRanges(ranges: readonly TextRange[]): TextRange[] {
  const out: TextRange[] = [];
  for (const [start, end] of [...ranges].sort((a, b) => a[0] - b[0])) {
    const last = out.at(-1);
    if (last && start <= last[1]) last[1] = Math.max(last[1], end); else out.push([start, end]);
  }
  return out;
}

/**
 * 键入定位：从 from 往后找第一个以 typed 开头的，找到底再从头。连续敲同一个字母就轮流走。
 * read 给出一项能用来认的几个名字；没有名字的不参与。
 */
export function findByPrefix<T>(items: readonly T[], from: number, typed: string, read: (item: T) => string | null | undefined | readonly string[]): number {
  if (!typed || items.length === 0) return -1;
  const query = fold(typed);
  const same = [...query].every((letter) => letter === query[0]);
  const wanted = same ? query[0]! : query;
  const start = same ? from + 1 : Math.max(0, from);
  for (let step = 0; step < items.length; step += 1) {
    const at = (start + step) % items.length;
    const names = read(items[at]!);
    for (const name of typeof names === "string" ? [names] : names ?? []) {
      const trimmed = name.trim();
      if (fold(trimmed).startsWith(wanted) || pinyinInitials(trimmed).startsWith(wanted)) return at;
    }
  }
  return -1;
}

/** query 里的每个词在 text 里的位置，大小写和全角半角不论。 */
export function findRanges(text: string, query: string | readonly string[]): TextRange[] {
  const folded = fold(text), out: TextRange[] = [];
  for (const term of (typeof query === "string" ? query.split(/\s+/u) : query).map(fold).filter(Boolean))
    for (let at = folded.indexOf(term); at >= 0; at = folded.indexOf(term, at + term.length)) out.push([at, at + term.length]);
  return joinRanges(out);
}
