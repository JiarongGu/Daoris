/** 终端文字的样子：颜色、字形与链接，以及改变它们的控制序列。 */

/** 调色板里的一格（0 到 255），或程序自己给的 `#rrggbb`。 */
export type AnsiColor = number | string;

export interface AnsiStyle {
  readonly fg?: AnsiColor;
  readonly bg?: AnsiColor;
  readonly bold?: boolean;
  readonly dim?: boolean;
  readonly italic?: boolean;
  readonly underline?: boolean;
  readonly strike?: boolean;
  readonly inverse?: boolean;
  readonly hidden?: boolean;
  readonly link?: string;
}

// 一样的样式共用一个对象：相邻两段比引用就知道能不能接上，怎么画也只算一次。
const styles = new Map<string, AnsiStyle>();

function shared(style: AnsiStyle): AnsiStyle | undefined {
  const kept = Object.entries(style).filter(([, value]) => value !== undefined && value !== false);
  if (!kept.length) return undefined;
  const key = kept.map(([name, value]) => `${name}=${value}`).sort().join(";");
  const known = styles.get(key);
  if (known) return known;
  // 每个字都换一种真彩色的输出，不能一直攒着。
  if (styles.size > 4096) styles.clear();
  const fresh = Object.fromEntries(kept) as AnsiStyle;
  styles.set(key, fresh);
  return fresh;
}

const hex = (parts: readonly number[]) => `#${parts.map((part) => Math.max(0, Math.min(255, part || 0)).toString(16).padStart(2, "0")).join("")}`;

/** 读扩展色（`5;n` 或 `2;r;g;b`）和它占了几个参数。冒号写法前面可以多一个色彩空间。 */
function extended(parts: readonly number[], colon: boolean): { color?: AnsiColor; used: number } {
  if (parts[0] === 5) return { color: Math.max(0, Math.min(255, parts[1] || 0)), used: 2 };
  if (parts[0] === 2) return { color: hex(colon && parts.length > 4 ? parts.slice(2, 5) : parts.slice(1, 4)), used: 4 };
  return { used: 1 };
}

function apply(style: AnsiStyle | undefined, parameters: string): AnsiStyle | undefined {
  let next: { -readonly [Key in keyof AnsiStyle]: AnsiStyle[Key] } = { ...style };
  const codes = parameters.split(";");
  for (let index = 0; index < codes.length; index++) {
    const [head, ...parts] = codes[index].split(":");
    const code = Number(head) || 0;
    if (code === 38 || code === 48 || code === 58) {
      const { color, used } = extended((parts.length ? parts : codes.slice(index + 1)).map(Number), parts.length > 0);
      if (!parts.length) index += used;
      if (code === 38) next.fg = color;
      if (code === 48) next.bg = color;
    }
    else if (code === 0) next = { link: next.link };
    else if (code === 1) next.bold = true;
    else if (code === 2) next.dim = true;
    else if (code === 3) next.italic = true;
    else if (code === 4) next.underline = parts[0] !== "0";
    else if (code === 7) next.inverse = true;
    else if (code === 8) next.hidden = true;
    else if (code === 9) next.strike = true;
    else if (code === 21) next.underline = true;
    else if (code === 22) next.bold = next.dim = undefined;
    else if (code === 23) next.italic = undefined;
    else if (code === 24) next.underline = undefined;
    else if (code === 27) next.inverse = undefined;
    else if (code === 28) next.hidden = undefined;
    else if (code === 29) next.strike = undefined;
    else if (code >= 30 && code <= 37) next.fg = code - 30;
    else if (code === 39) next.fg = undefined;
    else if (code >= 40 && code <= 47) next.bg = code - 40;
    else if (code === 49) next.bg = undefined;
    else if (code >= 90 && code <= 97) next.fg = code - 82;
    else if (code >= 100 && code <= 107) next.bg = code - 92;
  }
  return shared(next);
}

// 同一支笔接同一个序列，结果总是一样的。一份输出里来回就那么几种。
const plain: AnsiStyle = {};
const steps = new WeakMap<AnsiStyle, Map<string, AnsiStyle | undefined>>();

/** 一个「选择字形」序列之后的样式。 */
export function restyle(style: AnsiStyle | undefined, parameters: string): AnsiStyle | undefined {
  const from = style ?? plain;
  let known = steps.get(from);
  if (!known) steps.set(from, known = new Map());
  if (known.has(parameters)) return known.get(parameters);
  if (known.size > 256) known.clear();
  const next = apply(style, parameters);
  known.set(parameters, next);
  return next;
}

/** 程序可以给一段文字附上地址。认网址、邮箱和文件，别的不当链接。 */
export function linked(style: AnsiStyle | undefined, address: string): AnsiStyle | undefined {
  return shared({ ...style, link: /^(?:https?|mailto|file):\S+$/i.test(address) ? address : undefined });
}

const CUBE = [0, 95, 135, 175, 215, 255];

/** 颜色的写法。前 16 色跟着主题走，其余按标准色阶换算。 */
export function ansiColor(color: AnsiColor): string {
  if (typeof color === "string") return color;
  if (color < 16) return `var(--du-developer-ansi-${color})`;
  if (color >= 232) return hex(Array<number>(3).fill(8 + (color - 232) * 10));
  const at = color - 16;
  return hex([CUBE[Math.floor(at / 36)], CUBE[Math.floor(at / 6) % 6], CUBE[at % 6]]);
}
