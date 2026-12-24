// 粘贴来的密钥常带着引号、变量名、空格和看不见的字。先收拾干净，再判断像不像。

const invisible = /[\u200b-\u200f\u2028\u2029\u2060\ufeff]/gu;
const quotes = /^["'`“”‘’]+|["'`“”‘’]+$/gu;

/** 认得 `export NAME="…"`、`NAME=…`、`Authorization: Bearer …`、引号和换行。 */
export function cleanSecret(text: string): string {
  let out = text.replace(invisible, "").replace(/[\uff01-\uff5e]/gu, (char) => String.fromCharCode(char.charCodeAt(0) - 0xfee0)).trim();
  // 末尾的等号是编码的一部分，不当成赋值；多行的是证书或 JSON，换行有意义，不动它。
  if (/\n.*\S/u.test(out)) return out;
  out = out.replace(/^(?:export\s+|set\s+|\$env:)?[A-Za-z_][A-Za-z0-9_]*\s*=\s*(?=["'“‘]?[^\s=])/u, "").replace(/^authorization\s*:\s*/iu, "").replace(quotes, "");
  return out.replace(/^bearer\s+/iu, "").replace(quotes, "").trim();
}

/** 复制时夹进了空白或中文，多半是没复制对。 */
export const looksBroken = (secret: string): boolean => !secret.includes("\n") && /\s|[^\x21-\x7e]/u.test(secret);

const hide = (part: string, keep: number) => part.slice(0, keep) + "•".repeat(Math.min(5, Math.max(2, part.length - keep)));

/** 只露头和域名的结尾：lin@example.com 变成 l••@e•••••.com。别人看着屏幕时用。 */
export function concealHandle(handle: string): string {
  const at = handle.lastIndexOf("@");
  if (at < 1) return hide(handle, 1);
  const domain = handle.slice(at + 1), dot = domain.lastIndexOf(".");
  return `${hide(handle.slice(0, at), 1)}@${dot > 0 ? hide(domain.slice(0, dot), 1) + domain.slice(dot) : hide(domain, 1)}`;
}

/** 分成几段好念好输。自带分隔的保持原样。 */
export function groupCode(code: string, size = 4): string[] {
  const parts = code.split(/[\s-]+/u).filter(Boolean);
  if (parts.length > 1) return parts;
  const whole = parts[0] ?? "", step = whole.length === 6 ? 3 : size;
  return Array.from({ length: Math.ceil(whole.length / step) }, (_, at) => whole.slice(at * step, (at + 1) * step));
}
