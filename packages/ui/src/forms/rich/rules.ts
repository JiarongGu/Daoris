import { caret, isList, isMention, makeBlock, plainOf, removeSpan, setLink, setType, slicePieces, styleAt, tidyPieces } from "./model.ts";
import type { Block, BlockType, Doc, Edit, MarkName, Piece, Point } from "./model.ts";

/** 边写边认的 Markdown 记号。中文输入法打出来的全角记号也认。 */
const openers: { shape: RegExp; type: BlockType; done?: boolean }[] = [
  { shape: /^[#＃]\s$/, type: "heading1" },
  { shape: /^[#＃]{2}\s$/, type: "heading2" },
  { shape: /^[#＃]{3}\s$/, type: "heading3" },
  { shape: /^[[【]\s?[\]】]\s$/, type: "todo" },
  { shape: /^[[【][xX][\]】]\s$/, type: "todo", done: true },
  { shape: /^[-*+·]\s$/, type: "bullet" },
  { shape: /^1(?:[.)．）]\s|、\s?)$/, type: "number" },
  { shape: /^[>》]\s$/, type: "quote" },
];

const pairs: { shape: RegExp; mark: MarkName; edge: number }[] = [
  { shape: /\*\*([^*\n]+)\*\*$/, mark: "bold", edge: 2 },
  { shape: /~~([^~\n]+)~~$/, mark: "strike", edge: 2 },
  { shape: /`([^`\n]+)`$/, mark: "code", edge: 1 },
  { shape: /(?<![*\w])\*([^*\n]+)\*$/, mark: "italic", edge: 1 },
];

/** 刚写完一个字之后，看看是不是凑成了一个记号。没有就返回 null。 */
export function applyRules(doc: Doc, at: Point): Edit | null {
  const block = doc[at.block];
  if (!block || block.type === "code") return null;
  const text = plainOf(block).slice(0, at.offset);

  const title = block.type.startsWith("heading");
  if (block.type === "paragraph" || title || isList(block.type)) {
    const opener = openers.find(({ shape, type }) => shape.test(text) && type !== block.type && (block.type === "paragraph" || (title ? type.startsWith("heading") : type === "todo")));
    if (opener) {
      const cut = removeSpan(doc, { anchor: { block: at.block, offset: 0 }, focus: at });
      const made = setType(cut.doc, cut.span, opener.type);
      return opener.done ? { ...made, doc: made.doc.map((one, index) => (index === at.block ? { ...one, done: true } : one)) } : made;
    }
  }
  if (block.type === "paragraph") {
    const code = /\s$/.test(text) ? fenceAt(doc, at) : null;
    if (code) return code;
    if (/^(?:---|——)$/.test(text) && plainOf(block).length === at.offset) {
      return replaceBlock(doc, at.block, [makeBlock("divider"), makeBlock()], 1);
    }
  }
  for (const { shape, mark, edge } of pairs) {
    const found = shape.exec(text);
    if (!found || !found[1]!.trim() || found[1]!.startsWith(" ") || found[1]!.endsWith(" ")) continue;
    const from = found.index;
    const inner = slicePieces(block.pieces, from + edge, at.offset - edge).map((piece): Piece =>
      isMention(piece) ? piece : { ...piece, marks: [...new Set([...(piece.marks ?? []), mark])] });
    const pieces = tidyPieces([...slicePieces(block.pieces, 0, from), ...inner, ...slicePieces(block.pieces, at.offset)]);
    return {
      doc: doc.map((one, index) => (index === at.block ? { ...one, pieces } : one)),
      span: caret(at.block, at.offset - edge * 2),
      // 记号合上了，后面的字回到原来的样式
      style: styleAt(block, from),
    };
  }
  return null;
}

/** 整段只有 ``` 或 ```ts：空格或回车之后变成代码块 */
export function fenceAt(doc: Doc, at: Point): Edit | null {
  const block = doc[at.block];
  if (block?.type !== "paragraph" || plainOf(block).length !== at.offset) return null;
  const fence = /^(?:```|···)([\w+#-]*)\s?$/.exec(plainOf(block));
  return fence ? replaceBlock(doc, at.block, [makeBlock("code", [], fence[1] ? { language: fence[1] } : {})], 0) : null;
}

function replaceBlock(doc: Doc, at: number, blocks: Block[], stay: number): Edit {
  return { doc: [...doc.slice(0, at), ...blocks, ...doc.slice(at + 1)], span: caret(at + stay, 0) };
}

const address = /(?:https?:\/\/|www\.)[^\s<>"'，。；、（）]+[^\s<>"'，。；、（）.,;:!?)]$/i;

/** 写完一个地址再按空格或回车，把它变成链接。 */
export function linkBefore(doc: Doc, at: Point): Doc | null {
  const block = doc[at.block];
  if (!block || block.type === "code") return null;
  const found = address.exec(plainOf(block).slice(0, at.offset));
  if (!found) return null;
  const span = { anchor: { block: at.block, offset: found.index }, focus: at };
  if (slicePieces(block.pieces, found.index, at.offset).some((piece) => isMention(piece) || piece.link)) return null;
  return setLink(doc, span, normalizeLink(found[0])).doc;
}

/** 只收安全的地址；缺协议的补上 https。认不出返回 null。 */
export function normalizeLink(text: string): string | null {
  const plain = text.trim();
  if (!plain || /\s/.test(plain)) return null;
  const full = /^[a-z][a-z\d+.-]*:/i.test(plain) && !/^[\w.-]+:\d+/.test(plain) ? plain : /^[^@/\s]+@[^@\s]+\.[^@\s]+$/.test(plain) ? `mailto:${plain}` : `https://${plain}`;
  try {
    const url = new URL(full);
    if (!/^(?:https?|mailto):$/.test(url.protocol)) return null;
    return url.protocol === "mailto:" || /\.|^localhost$|:/.test(url.hostname) ? full : null;
  } catch {
    return null;
  }
}
