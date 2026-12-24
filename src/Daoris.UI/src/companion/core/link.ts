/*
  回到会话的地址：scheme://session/编号?message=…&draft=…&from=…
  scheme 由宿主定，这里不带默认值。链接谁都能写，读出来的只是请求，不能当作已经同意。
*/
import type { SessionLink } from "../types.ts";

export type LinkFault = "empty" | "malformed" | "scheme" | "target" | "long";

export type LinkReading =
  | { ok: true; scheme: string; link: SessionLink }
  | { ok: false; fault: LinkFault };

/** 各家系统能稳妥传递的长度。 */
const LONGEST = 8000;
const form = /^([a-z][a-z0-9+.-]*):\/\/session\/([^/?#]+)\/?(?:\?([^#]*))?(?:#.*)?$/iu;
/* 看不见的控制字符，以及会让文字倒着显示的方向标记。换行与制表照留。 */
const unseen = /[\u0000-\u0008\u000b-\u001f\u007f-\u009f\u200e\u200f\u202a-\u202e\u2066-\u2069]/gu;
const visible = (text: string | null): string | undefined => text?.replace(/\r\n?/gu, "\n").replace(unseen, "") || undefined;

export function buildSessionLink(scheme: string, { session, message, draft, from }: SessionLink): string {
  const query = new URLSearchParams();
  if (message) query.set("message", message);
  if (draft) query.set("draft", draft);
  if (from) query.set("from", from);
  const tail = query.toString();
  return `${scheme}://session/${encodeURIComponent(session)}${tail ? `?${tail}` : ""}`;
}

/** 读一个从外面来的地址。只认 schemes 里的，读不懂时说清楚是哪一种不对。 */
export function readSessionLink(text: string, { schemes, longest = LONGEST }: { schemes: readonly string[]; longest?: number }): LinkReading {
  const trimmed = text.trim();
  if (!trimmed) return { ok: false, fault: "empty" };
  if (trimmed.length > longest) return { ok: false, fault: "long" };
  const scheme = /^([a-z][a-z0-9+.-]*):/iu.exec(trimmed)?.[1]?.toLowerCase();
  if (!scheme) return { ok: false, fault: "malformed" };
  if (!schemes.some((known) => known.toLowerCase() === scheme)) return { ok: false, fault: "scheme" };
  const found = form.exec(trimmed);
  if (!found) return { ok: false, fault: "target" };
  let session: string | undefined;
  try { session = visible(decodeURIComponent(found[2]!))?.trim(); } catch { return { ok: false, fault: "malformed" }; }
  if (!session) return { ok: false, fault: "target" };
  const query = new URLSearchParams(found[3] ?? "");
  const link: SessionLink = { session };
  const [message, draft, from] = [visible(query.get("message")), visible(query.get("draft")), visible(query.get("from"))];
  if (message) link.message = message;
  if (draft) link.draft = draft;
  if (from) link.from = from;
  return { ok: true, scheme, link };
}
