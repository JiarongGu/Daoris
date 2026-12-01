/// Authored text as blocks and inline runs, so a molecule can draw it with atoms: paragraphs, bulleted and numbered lists, fenced code, inline code, bold and
/// links. It reads the shape of what was written and judges nothing about it. Tables and images are not read (D386, left out).
export type Inline = { kind: "text" | "code" | "strong" | "link"; text: string; href?: string };
export type Block =
  | { kind: "paragraph"; runs: Inline[] }
  | { kind: "list"; ordered: boolean; items: Inline[][] }
  | { kind: "code"; text: string };

const inline = /`([^`]+)`|\*\*([^*]+)\*\*|(https?:\/\/[^\s)]+)/g;

export function runs(text: string): Inline[] {
  const found: Inline[] = [];
  let last = 0;
  for (const m of text.matchAll(inline)) {
    if (m.index > last) found.push({ kind: "text", text: text.slice(last, m.index) });
    if (m[1] !== undefined) found.push({ kind: "code", text: m[1] });
    else if (m[2] !== undefined) found.push({ kind: "strong", text: m[2] });
    else found.push({ kind: "link", text: m[3]!, href: m[3] });
    last = m.index + m[0].length;
  }
  if (last < text.length) found.push({ kind: "text", text: text.slice(last) });
  return found;
}

const bullet = /^\s*(?:[-*]|(\d+)[.)])\s+(.*)$/;

export function blocks(text: string): Block[] {
  const out: Block[] = [];
  const lines = text.replace(/\r\n?/g, "\n").split("\n");
  let paragraph: string[] = [];
  const flush = () => {
    if (paragraph.length > 0) out.push({ kind: "paragraph", runs: runs(paragraph.join("\n")) });
    paragraph = [];
  };
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i]!;
    if (line.trimStart().startsWith("```")) {
      flush();
      const body: string[] = [];
      for (i++; i < lines.length && !lines[i]!.trimStart().startsWith("```"); i++) body.push(lines[i]!);
      out.push({ kind: "code", text: body.join("\n") });
    } else if (line.trim() === "") flush();
    else if (bullet.test(line)) {
      flush();
      const ordered = bullet.exec(line)![1] !== undefined;
      const items: Inline[][] = [];
      for (; i < lines.length && bullet.test(lines[i]!); i++) items.push(runs(bullet.exec(lines[i]!)![2]!));
      i--;
      out.push({ kind: "list", ordered, items });
    } else paragraph.push(line);
  }
  flush();
  return out;
}
