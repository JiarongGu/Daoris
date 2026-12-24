import type { Archive } from "./bytes.ts";

/// An element by its name without its prefix, since two programs seldom choose the same one. An attribute answers to both.
export type Tag = { name: string; attrs: Record<string, string>; kids: (Tag | string)[] };

const entities: Record<string, string> = { amp: "&", lt: "<", gt: ">", quot: '"', apos: "'", nbsp: "\u00a0", copy: "©", reg: "®", mdash: "—", ndash: "–", hellip: "…",
  ldquo: "“", rdquo: "”", lsquo: "‘", rsquo: "’", bull: "•", middot: "·", times: "×", laquo: "«", raquo: "»", ensp: "\u2002", emsp: "\u2003", trade: "™", deg: "°" };
export const unescape = (text: string) => text.includes("&") ? text.replace(/&(?:#(\d+)|#x([\da-f]+)|(\w+));/gi, (whole, ten, hex, name) => {
  if (name) return entities[name] ?? whole;
  const code = ten ? Number(ten) : parseInt(hex, 16);
  return code > 0 && code < 0x110000 ? String.fromCodePoint(code) : "";
}) : text;
export const escape = (text: string) => text.replace(/[\u0000-\u0008\u000b\u000c\u000e-\u001f\ufffe\uffff]/g, "")
  .replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;").replaceAll('"', "&quot;");

const local = (name: string) => name.slice(name.indexOf(":") + 1);
const opening = /<([^\s/>]+)((?:\s+[^\s=>/]+(?:\s*=\s*(?:"[^"]*"|'[^']*'|[^\s"'>]+))?)*)\s*(\/?)>/y;
const attribute = /([^\s=]+)(?:\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s"']+)))?/g;
const alone = new Set(["br", "hr", "img", "meta", "link", "input", "col", "wbr", "source"]);

/// Reads markup into a tree. `loose` also takes a web page as people write it, whose single elements are never closed.
export function parse(text: string, loose = false): Tag {
  const root: Tag = { name: "", attrs: {}, kids: [] }, stack = [root];
  const skip = (mark: string, from: number) => { const end = text.indexOf(mark, from); return end < 0 ? text.length : end + mark.length; };
  for (let at = 0; at < text.length;) {
    const open = text.indexOf("<", at), top = stack.at(-1)!;
    if (open < 0) { if (at < text.length) top.kids.push(unescape(text.slice(at))); break; }
    if (open > at) top.kids.push(unescape(text.slice(at, open)));
    if (text.startsWith("<!--", open)) at = skip("-->", open);
    else if (text.startsWith("<![CDATA[", open)) { at = skip("]]>", open); top.kids.push(text.slice(open + 9, at - 3)); }
    else if (text[open + 1] === "?" || text[open + 1] === "!") at = skip(">", open);
    else if (text[open + 1] === "/") {
      at = skip(">", open);
      const name = local(text.slice(open + 2, at - 1).trim()), depth = stack.findLastIndex(tag => tag.name === (loose ? name.toLowerCase() : name));
      if (depth > 0) stack.length = depth;
    }
    else {
      opening.lastIndex = open;
      const match = opening.exec(text);
      if (!match) { top.kids.push("<"); at = open + 1; continue; }
      at = opening.lastIndex;
      const name = loose ? local(match[1]!).toLowerCase() : local(match[1]!), attrs: Record<string, string> = {};
      for (const [, key, double, single, bare] of match[2]!.matchAll(attribute)) {
        const value = unescape(double ?? single ?? bare ?? "");
        attrs[key!] = value;
        if (key!.includes(":")) attrs[local(key!)] ??= value;
      }
      const tag: Tag = { name, attrs, kids: [] };
      top.kids.push(tag);
      if (loose && (name === "script" || name === "style")) at = skip(`</${match[1]}>`, at);
      else if (!match[3] && !(loose && alone.has(name))) stack.push(tag);
    }
  }
  return root;
}

export const isTag = (kid: Tag | string): kid is Tag => typeof kid !== "string";
export const tags = (tag: Tag | undefined, name?: string): Tag[] => tag ? tag.kids.filter((kid): kid is Tag => isTag(kid) && (!name || kid.name === name)) : [];
/// The element at the end of a path of names.
export const down = (tag: Tag | undefined, ...names: string[]): Tag | undefined =>
  names.reduce<Tag | undefined>((found, name) => found?.kids.find((kid): kid is Tag => isTag(kid) && kid.name === name), tag);
/// Every element of a name, however deep. One found is not looked into.
export function deep(tag: Tag | undefined, name: string): Tag[] {
  return tags(tag).flatMap(kid => kid.name === name ? [kid] : deep(kid, name));
}
export const words = (tag: Tag | string | undefined): string => tag === undefined ? "" : isTag(tag) ? tag.kids.map(words).join("") : tag;
/// A yes or no property that is on by being there.
export const on = (tag: Tag | undefined) => !!tag && !/^(0|false|off|none)$/i.test(tag.attrs.val ?? "");

const folder = (path: string) => path.split("/").slice(0, -1);
/// A path written inside a file of an archive, from that file.
export function beside(path: string, address: string): string {
  if (address.startsWith("/")) return address.slice(1);
  const parts = folder(path);
  for (const part of address.split("/")) {
    if (part === "..") parts.pop();
    else if (part && part !== ".") parts.push(part);
  }
  return parts.join("/");
}

/// What a part of an office document points at, by the name it uses for each.
export function relations(archive: Archive, path: string): Map<string, { to: string; kind: string; outside: boolean }> {
  const text = archive.text([...folder(path), "_rels", path.split("/").at(-1) + ".rels"].join("/"));
  return new Map(text ? deep(parse(text), "Relationship").map(({ attrs }) => {
    const outside = attrs.TargetMode === "External";
    return [attrs.Id!, { to: outside ? attrs.Target! : beside(path, attrs.Target ?? ""), kind: attrs.Type?.split("/").at(-1) ?? "", outside }];
  }) : []);
}
