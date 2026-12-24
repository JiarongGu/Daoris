import {
  before, breakBlock, caret, changeBlock, clearMarks, copySpan, edges, emptyDoc, eraseBack, eraseForward, flipMark, hasMark, insertBlocks,
  insertPieces, insertText, insertVoid, isCaret, isMention, isVoid, keepPoint, keepSpan, linkAround, makeBlock, moveBlocks, plainOf, removeSpan,
  samePoint, setLink, setType, shiftIndent, slicePieces, styleAt, toggleMark, wholeSpan,
} from "./model.ts";
import type { Block, BlockType, Doc, Edit, MarkName, Mention, Point, Reach, Span, Style } from "./model.ts";
import { applyRules, fenceAt, linkBefore } from "./rules.ts";

export interface RichState {
  doc: Doc;
  span: Span;
  /** 选好了样式还没打字：接下来的字用它 */
  style: Style | null;
  canUndo: boolean;
  canRedo: boolean;
  focused: boolean;
}

interface Step {
  doc: Doc;
  span: Span;
}

/** 编辑器的状态与全部命令。工具栏、快捷键、建议列表都只通过它改内容。 */
export class RichStore {
  state: RichState;
  readOnly = false;
  /** 内容变了（不含光标移动） */
  onDoc: ((doc: Doc) => void) | null = null;
  /** 让页面拿回焦点，由编辑器组件接上 */
  takeFocus: (() => void) | null = null;

  private readonly listeners = new Set<() => void>();
  private past: Step[] = [];
  private future: Step[] = [];
  private lastKind = "";
  private lastTime = 0;
  /** 刚才那一下是自动格式：紧接着退格就还原 */
  private automatic = false;

  constructor(doc: Doc) {
    const start = doc.length ? doc : emptyDoc();
    this.state = { doc: start, span: caret(0, 0), style: null, canUndo: false, canRedo: false, focused: false };
  }

  readonly subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };

  readonly snapshot = (): RichState => this.state;

  private put(change: Partial<RichState>): void {
    const doc = this.state.doc;
    this.state = { ...this.state, ...change, canUndo: this.past.length > 0, canRedo: this.future.length > 0 };
    for (const listener of [...this.listeners]) listener();
    if (this.state.doc !== doc) this.onDoc?.(this.state.doc);
  }

  /** 做一次改动。连着打字、连着删除合成一步，停顿或换了动作就另起一步。 */
  edit(next: Edit, kind = ""): void {
    if (this.readOnly) return;
    const { doc, span } = this.state;
    if (next.doc === doc) {
      this.put({ span: next.span, ...(next.style ? { style: next.style } : {}) });
      return;
    }
    const now = Date.now();
    const joined = kind !== "" && kind === this.lastKind && now - this.lastTime < 700 && this.past.length > 0;
    if (!joined) {
      this.past.push({ doc, span });
      if (this.past.length > 300) this.past.shift();
    }
    this.future = [];
    this.lastKind = kind;
    this.lastTime = now;
    this.automatic = false;
    this.put({ doc: next.doc, span: keepSpan(next.doc, next.span), style: next.style ?? null });
  }

  select(span: Span): void {
    const next = keepSpan(this.state.doc, span);
    if (samePoint(next.anchor, this.state.span.anchor) && samePoint(next.focus, this.state.span.focus)) return;
    this.lastKind = "";
    this.automatic = false;
    this.put({ span: next, style: null });
  }

  setFocused(focused: boolean): void {
    if (focused !== this.state.focused) this.put({ focused });
  }

  /** 外面给了另一份内容：清掉撤销记录 */
  reset(doc: Doc): void {
    const next = doc.length ? doc : emptyDoc();
    this.past = [];
    this.future = [];
    this.lastKind = "";
    this.state = { ...this.state, doc: next, span: keepSpan(next, this.state.span), style: null, canUndo: false, canRedo: false };
    for (const listener of [...this.listeners]) listener();
  }

  undo(): void {
    this.travel(this.past, this.future);
  }

  redo(): void {
    this.travel(this.future, this.past);
  }

  private travel(from: Step[], to: Step[]): void {
    const step = from.pop();
    if (!step || this.readOnly) return;
    to.push({ doc: this.state.doc, span: this.state.span });
    this.lastKind = "";
    this.automatic = false;
    this.put({ doc: step.doc, span: keepSpan(step.doc, step.span), style: null });
  }

  /* ---------- 打字 ---------- */

  type(text: string): void {
    const { doc, span, style } = this.state;
    const [start] = edges(span);
    // 选中几个字再按反引号，是把它们变成代码，而不是替换掉
    if (text === "`" && !isCaret(span) && start.block === span.focus.block && start.block === span.anchor.block) return this.toggle("code");
    if (/^[\s\n]$/.test(text) && isCaret(span)) {
      const linked = linkBefore(doc, span.focus);
      if (linked) this.edit({ doc: linked, span }, "");
    }
    this.edit(insertText(this.state.doc, this.state.span, text, style ?? undefined), "type");
    this.recognize();
  }

  /** 看刚写完的字是不是凑成了记号 */
  recognize(): void {
    if (!isCaret(this.state.span)) return;
    const made = applyRules(this.state.doc, this.state.span.focus);
    if (!made) return;
    this.edit(made, "rule");
    this.automatic = true;
  }

  /** 输入法写完一段：把这一段的新旧文字比一比，只改不同的部分 */
  compose(block: number, text: string, at: number): void {
    const target = this.state.doc[block];
    if (!target) return;
    const old = plainOf(target);
    let head = 0;
    while (head < old.length && head < text.length && old[head] === text[head]) head += 1;
    // 光标左边的才是刚写的：连着相同的字时以光标为准
    const inserted = Math.max(0, text.length - old.length);
    if (inserted) head = Math.min(head, Math.max(0, at - inserted));
    let tail = 0;
    while (tail < old.length - head && tail < text.length - head && old[old.length - 1 - tail] === text[text.length - 1 - tail]) tail += 1;
    const span = { anchor: { block, offset: head }, focus: { block, offset: old.length - tail } };
    const added = text.slice(head, text.length - tail);
    if (!added && isCaret(span)) return;
    const style = this.state.style ?? styleAt(target, head);
    const next = added ? insertText(this.state.doc, span, added, style) : removeSpan(this.state.doc, span);
    this.edit({ doc: next.doc, span: caret(block, at) }, "type");
    this.recognize();
  }

  enter(): void {
    const { doc, span } = this.state;
    if (isCaret(span)) {
      const code = fenceAt(doc, span.focus);
      if (code) {
        this.edit(code);
        this.automatic = true;
        return;
      }
      const linked = linkBefore(doc, span.focus);
      if (linked) this.edit({ doc: linked, span }, "");
    }
    this.edit(breakBlock(this.state.doc, this.state.span));
  }

  newline(): void {
    this.edit(insertText(this.state.doc, this.state.span, "\n", this.state.style ?? undefined), "type");
  }

  erase(way: "back" | "forward", reach: Reach = "letter"): void {
    if (way === "back" && this.automatic) {
      this.automatic = false;
      return this.undo();
    }
    const { doc, span } = this.state;
    if (this.whole()) return this.clear();
    this.edit((way === "back" ? eraseBack : eraseForward)(doc, span, reach), isCaret(span) && reach === "letter" ? "erase" : "");
  }

  remove(): void {
    if (this.whole()) return this.clear();
    if (!isCaret(this.state.span)) this.edit(removeSpan(this.state.doc, this.state.span));
  }

  paste(blocks: Doc): void {
    this.edit(insertBlocks(this.state.doc, this.state.span, blocks));
  }

  /** 粘贴一个地址：选着字就给字加链接，没选就写成链接 */
  pasteLink(text: string, href: string): void {
    const { doc, span } = this.state;
    if (doc[edges(span)[0].block]?.type === "code") return this.edit(insertText(doc, span, text, { marks: [] }));
    if (!isCaret(span)) this.edit(setLink(doc, span, href));
    else this.edit({ ...insertPieces(doc, span, [{ text, link: href }]), style: { marks: [] } });
  }

  /** 把一段内容拖到别处 */
  drag(to: Point): void {
    const { doc, span } = this.state;
    const [start, end] = edges(span);
    if (isCaret(span) || (!before(to, start) && !before(end, to))) return;
    const moved = copySpan(doc, span);
    if (before(to, start)) {
      const cut = removeSpan(doc, span);
      this.edit(insertBlocks(cut.doc, { anchor: to, focus: to }, moved));
    } else {
      const put = insertBlocks(doc, { anchor: to, focus: to }, moved);
      const cut = removeSpan(put.doc, span);
      this.edit({ doc: cut.doc, span: cut.span });
    }
  }

  /* ---------- 命令 ---------- */

  toggle(mark: MarkName): void {
    const { doc, span, style } = this.state;
    if (this.readOnly) return;
    if (!isCaret(span)) return this.edit(toggleMark(doc, span, mark));
    if (doc[span.focus.block]?.type === "code") return;
    const now = style ?? styleAt(doc[span.focus.block], span.focus.offset);
    this.put({ style: { ...now, marks: flipMark(now.marks, mark) } });
  }

  clearStyle(): void {
    this.edit({ ...clearMarks(this.state.doc, this.state.span), style: { marks: [] } });
  }

  setType(type: BlockType): void {
    this.edit(setType(this.state.doc, this.state.span, type));
  }

  indent(by: 1 | -1): void {
    this.edit(shiftIndent(this.state.doc, this.state.span, by));
  }

  move(by: 1 | -1): void {
    this.edit(moveBlocks(this.state.doc, this.state.span, by));
  }

  link(href: string | null, text?: string): void {
    const { doc, span } = this.state;
    const around = isCaret(span) ? linkAround(doc, span.focus) : null;
    const target = around?.span ?? span;
    if (isCaret(target)) {
      if (href) this.edit({ ...insertPieces(doc, span, [{ text: text || href, link: href }]), style: { marks: [] } });
      return;
    }
    const [start, end] = edges(target);
    if (href && text && start.block === end.block && text !== plainOf(doc[start.block]!).slice(start.offset, end.offset)) {
      const { marks } = styleAt(doc[start.block], start.offset + 1);
      return this.edit(insertPieces(doc, target, [{ text, link: href, ...(marks.length ? { marks } : {}) }]));
    }
    this.edit({ doc: setLink(doc, target, href).doc, span });
  }

  mention(mention: Mention, from?: Point): void {
    const { doc, span } = this.state;
    const target = from ? { anchor: from, focus: span.focus } : span;
    this.edit(insertPieces(doc, target, [{ mention }, { text: " " }]));
  }

  insert(text: string, from?: Point): void {
    const { doc, span } = this.state;
    this.edit(insertText(doc, from ? { anchor: from, focus: span.focus } : span, text));
  }

  /** 去掉触发建议的那几个字 */
  eat(from: Point): void {
    this.edit(removeSpan(this.state.doc, { anchor: from, focus: this.state.span.focus }));
  }

  divider(): void {
    this.edit(insertVoid(this.state.doc, this.state.span, makeBlock("divider")));
  }

  picture(src: string, alt = ""): void {
    this.edit(insertVoid(this.state.doc, this.state.span, makeBlock("picture", [], { src, alt })));
  }

  change(at: number, change: Partial<Omit<Block, "id" | "pieces">>): void {
    this.edit({ doc: changeBlock(this.state.doc, at, change), span: this.state.span });
  }

  /** 离开这一段：紧接着开一段正文 */
  leave(): void {
    const { doc, span } = this.state;
    const at = edges(span)[1].block + 1;
    this.edit({ doc: [...doc.slice(0, at), makeBlock(), ...doc.slice(at)], span: caret(at, 0) });
  }

  /** 末尾是代码、引用或图片时，往下再给一段正文 */
  below(): boolean {
    const { doc } = this.state;
    const last = doc[doc.length - 1]!;
    if (last.type === "paragraph") return false;
    this.edit({ doc: [...doc, makeBlock()], span: caret(doc.length, 0) });
    return true;
  }

  selectAll(): void {
    const { doc, span } = this.state;
    const at = span.focus.block;
    const whole = { anchor: { block: at, offset: 0 }, focus: keepPoint(doc, { block: at, offset: Infinity }) };
    const [start, end] = edges(span);
    // 在代码块里先选中代码，再按一次才是全文
    const inside = doc[at]?.type === "code" && plainOf(doc[at]!) !== "" && !(samePoint(start, whole.anchor) && samePoint(end, whole.focus));
    this.select(inside ? whole : wholeSpan(doc));
  }

  /** 选着的就是全文：删掉之后回到一段空正文，不留下标题或列表的样子 */
  private whole(): boolean {
    const { doc, span } = this.state;
    if (isCaret(span) || (doc.length === 1 && doc[0]!.type === "code")) return false;
    const [start, end] = edges(span);
    const all = wholeSpan(doc);
    return samePoint(start, all.anchor) && samePoint(end, all.focus);
  }

  clear(): void {
    this.edit({ doc: emptyDoc(), span: caret(0, 0) });
  }

  /* ---------- 读取 ---------- */

  marks(): readonly MarkName[] {
    const { doc, span, style } = this.state;
    if (style) return style.marks;
    if (isCaret(span)) return styleAt(doc[span.focus.block], span.focus.offset).marks;
    return (["bold", "italic", "underline", "strike", "code"] as const).filter((mark) => hasMark(doc, span, mark));
  }

  /** 选区里的段落样式；不一致时返回 null */
  blockType(): BlockType | null {
    const { doc, span } = this.state;
    const [start, end] = edges(span);
    const kinds = new Set(doc.slice(start.block, end.block + 1).filter((block) => !isVoid(block)).map((block) => block.type));
    return kinds.size === 1 ? [...kinds][0]! : null;
  }

  linkHere(): { span: Span; href: string } | null {
    const { doc, span } = this.state;
    const [start, end] = edges(span);
    const around = linkAround(doc, start);
    return around && start.block === end.block && end.offset <= around.span.focus.offset ? around : null;
  }

  textOf(span: Span): string {
    return copySpan(this.state.doc, span).map((block) => slicePieces(block.pieces, 0).map((piece) => (isMention(piece) ? `@${piece.mention.label}` : piece.text)).join("")).join("\n");
  }
}
