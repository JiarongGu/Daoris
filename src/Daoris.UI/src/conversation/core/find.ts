// Finding words in what was given, and then the same words on the page. The places are marked by the browser over the text, so no element is changed.
import { firstRect, paint } from "../../documents/core/dom.ts";
import { fold } from "../../foundation/search.ts";
import type { ConversationEntry, ConversationHit, ConversationPlace, Moment } from "../types";
import { reaching } from "./follow";
import { piecesOf, type Piece } from "./text";

/** One place where the words stand. */
export interface Match { key: string; entry: string; piece: Piece; from: number; length: number; at?: Moment }

/** A place to go to, with what tells it from others that read the same. */
export interface Sought { key: string; entry: string; part: string; text: string; before: string; after: string; /** Which line of its part it is in, and what that line says. */ line: number; lines: number; row: string; /** How many of the same words in the same surroundings stand before it. */ twin: number }

const folded = new WeakMap<Piece, string>();
function small(piece: Piece): string {
  let text = folded.get(piece);
  if (text === undefined) folded.set(piece, text = fold(piece.text));
  return text;
}

/** How much is kept of the words around a place, on its own line. */
const near = 32;
const startOf = (text: string, at: number) => at > 0 ? text.lastIndexOf("\n", at - 1) + 1 : 0;
const endOf = (text: string, at: number) => { const end = text.indexOf("\n", at); return end < 0 ? text.length : end; };
const beside = (text: string, from: number, length: number, reach = near) => ({ before: text.slice(Math.max(startOf(text, from), from - reach), from), after: text.slice(from + length, Math.min(endOf(text, from + length), from + length + reach)) });

export interface Finding { matches: Match[]; /** There are more, further up. */ capped: boolean }

/** Looks for the same words again and again while the conversation grows. Only an entry that changed is looked through anew. */
export function finder(query: string, most = 2000): (entries: readonly ConversationEntry[]) => Finding {
  const wanted = fold(query.trim()), known = new WeakMap<ConversationEntry, Match[]>();
  const within = (entry: ConversationEntry) => {
    let found = known.get(entry);
    if (found) return found;
    found = [];
    for (const piece of piecesOf(entry)) {
      const text = small(piece);
      for (let from = text.indexOf(wanted); from >= 0 && found.length < most; from = text.indexOf(wanted, from + wanted.length)) found.push({ key: `${entry.id}\n${piece.part}\n${from}`, entry: entry.id, piece, from, length: wanted.length, at: entry.at });
    }
    known.set(entry, found);
    return found;
  };
  return entries => {
    if (!wanted) return { matches: [], capped: false };
    // From the newest back, so what is left out when there are too many is the oldest.
    const groups: Match[][] = [];
    let count = 0, n = entries.length;
    while (n > 0 && count < most) { const found = within(entries[--n]!); if (found.length) { groups.push(found); count += found.length; } }
    const matches = groups.reverse().flat();
    return { matches: count > most ? matches.slice(count - most) : matches, capped: count > most || n > 0 && count === most };
  };
}

const alikeAtEnd = (a: string, b: string) => { let n = 0; while (n < a.length && n < b.length && a[a.length - 1 - n] === b[b.length - 1 - n]) n++; return n; };
const alikeAtStart = (a: string, b: string) => { let n = 0; while (n < a.length && n < b.length && a[n] === b[n]) n++; return n; };

/** Which words of an entry a place means. The part may be a whole call or a whole attachment; what stands around the words settles the rest. */
export function matchOf(entry: ConversationEntry, { part, text = "", before = "", after = "" }: ConversationPlace): Match | undefined {
  const wanted = fold(text.trim()), all = piecesOf(entry), own = part === undefined ? all : all.filter(one => one.part === part || one.part.startsWith(`${part}/`)), left = fold(before), right = fold(after);
  if (!wanted) return;
  let best: Match | undefined, most = -1;
  for (const piece of own.length ? own : all) {
    const text = small(piece);
    for (let from = text.indexOf(wanted); from >= 0; from = text.indexOf(wanted, from + wanted.length)) {
      const alike = alikeAtEnd(text.slice(Math.max(0, from - left.length), from), left) + alikeAtStart(text.slice(from + wanted.length, from + wanted.length + right.length), right);
      if (alike > most) { most = alike; best = { key: `${entry.id}\n${piece.part}\n${from}`, entry: entry.id, piece, from, length: wanted.length, at: entry.at }; }
      if (!left && !right) return best;
    }
  }
  return best;
}

export function soughtOf({ key, entry, piece, from, length }: Match): Sought {
  const text = small(piece), wanted = text.slice(from, from + length), { before, after } = beside(text, from, length);
  let line = 0, lines = 1, twin = 0;
  for (let at = text.indexOf("\n"); at >= 0; at = text.indexOf("\n", at + 1)) { lines++; if (at < from) line++; }
  const whole = before + wanted + after;
  for (let at = text.indexOf(whole); at >= 0 && at < from - before.length; at = text.indexOf(whole, at + 1)) twin++;
  return { key, entry, part: piece.part, text: wanted, before, after, line, lines, row: piece.text.slice(startOf(text, from), endOf(text, from + length)), twin };
}

/** An entry, or a part of it, with no words to look for. */
export const placeOnly = (entry: string, part = ""): Sought => ({ key: `${entry}\n${part}`, entry, part, text: "", before: "", after: "", line: 0, lines: 1, row: "", twin: 0 });

export function placeOf({ entry, piece, from, length }: Match): ConversationPlace {
  return { entry, part: piece.part, text: piece.text.slice(from, from + length), ...beside(piece.text, from, length) };
}

/** A place as the lists show it: a little of what stands before it, and what follows on its line. */
export function hitOf(match: Match, conversation: string): ConversationHit {
  const { key, entry, piece, from, length, at } = match, { text } = piece, start = startOf(text, from), end = endOf(text, from + length), first = Math.max(start, from - 24), last = Math.min(end, from + length + 96);
  return {
    id: `${conversation}\n${key}`, conversation, entry, at, who: piece.who, source: piece.source, about: piece.about, place: placeOf(match),
    text: `${first > start ? "…" : ""}${text.slice(first, last).trim()}${last < end ? "…" : ""}`,
  };
}

/* On the page. Everything that can be found stands in an element that names its part. */

const block = "p, li, td, th, dt, dd, h3, h4, h5, h6, blockquote, footer, b, small, .du-documents-callout-head, .du-developer-block-line, .du-developer-row, .du-developer-diff-row";
const outside = "figcaption, [data-du-skip], .du-developer-block-more, .du-developer-file-header, .du-developer-gutter, .du-conversation-tool-note, .du-foundation-hidden, [aria-hidden='true']";
const inline = "b, small";

interface Reading { text: string; nodes: { node: Text; from: number }[] }

/** The words an element shows, a line for each block. What only names or works the page is left out, and so is a part within this one. */
function shownIn(part: HTMLElement): Reading {
  const nodes: Reading["nodes"] = [], walker = document.createTreeWalker(part, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT, {
    acceptNode: node => {
      if (!(node instanceof Element)) return NodeFilter.FILTER_ACCEPT;
      if (node.matches(outside) || node.hasAttribute("data-part") || node.hasAttribute("inert")) return NodeFilter.FILTER_REJECT;
      return node instanceof HTMLBRElement ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_SKIP;
    },
  });
  // Bold words and small ones are lines of their own only in a card, not in the middle of a sentence.
  const words = part.matches(".du-conversation-prose, [data-quotable]") || part.querySelector(".du-conversation-prose") !== null;
  let text = "", within: Element | null | undefined;
  while (walker.nextNode()) {
    const node = walker.currentNode;
    if (!(node instanceof Text)) { text += "\n"; continue; }
    let own = node.parentElement!.closest(block);
    while (words && own?.matches(inline)) own = own.parentElement!.closest(block);
    // A long line of a program's output goes on in the next row. It is still one line.
    if (within !== undefined && own !== within && !own?.hasAttribute("data-more")) text += "\n";
    within = own;
    nodes.push({ node, from: text.length });
    text += node.data;
  }
  return { text: fold(text), nodes };
}

function* placesIn(text: string, wanted: string) { for (let at = text.indexOf(wanted); at >= 0; at = text.indexOf(wanted, at + wanted.length)) yield at; }

function rangeAt({ nodes }: Reading, at: number, length: number): Range {
  const put = (at: number) => {
    let low = 0, high = nodes.length - 1;
    while (low < high) { const middle = (low + high + 1) >> 1; if (nodes[middle]!.from <= at) low = middle; else high = middle - 1; }
    const { node, from } = nodes[low]!;
    return [node, Math.min(node.length, at - from)] as const;
  };
  const range = document.createRange(), [first, start] = put(at), [last, end] = put(at + length - 1);
  range.setStart(first, start);
  range.setEnd(last, Math.min(last.length, end + 1));
  return range;
}

const reachable = (node: Element) => !node.closest("[inert]");

/** Every place in a row where the words can be seen. */
function rangesIn(row: Element, wanted: string): Range[] {
  return [...row.querySelectorAll<HTMLElement>("[data-part]")].filter(reachable).flatMap(part => { const read = shownIn(part); return [...placesIn(read.text, wanted)].map(at => rangeAt(read, at, wanted.length)); });
}

const middleOf = (node: Element | Range) => { const { top, height } = node.getBoundingClientRect(); return top + height / 2; };

/** The very words that were meant. Undefined while they are not drawn. */
export function locate(row: Element, { part, text, before, after, line, twin, row: said }: Sought): Range | undefined {
  for (const node of row.querySelectorAll<HTMLElement>(`[data-part="${CSS.escape(part)}"]`)) {
    if (!reachable(node)) continue;
    const read = shownIn(node);
    let best: number[] = [], most = -1;
    for (const at of placesIn(read.text, text)) {
      const alike = alikeAtEnd(read.text.slice(startOf(read.text, at), at), before) + alikeAtStart(read.text.slice(at + text.length, at + text.length + after.length), after);
      if (alike > most) { most = alike; best = [at]; } else if (alike === most) best.push(at);
    }
    const ranges = best.map(at => rangeAt(read, at, text.length)), scrollerOf = (range: Range) => range.startContainer.parentElement!.closest(".du-developer-scroller");
    if (ranges.length < 2) return ranges[0];
    // Of a long output only the lines around its own view are there, so counting from the top says nothing. Those lines carry their number, or the right one was brought to the middle.
    const numbered = node.querySelector(`.du-developer-row[aria-rowindex="${line + 1}"]`), own = numbered && fold(numbered.textContent).includes(fold(said)) && ranges.find(range => numbered.contains(range.startContainer));
    if (own) return own;
    if (!scrollerOf(ranges[0]!)) return ranges[Math.min(twin, ranges.length - 1)];
    const off = (range: Range) => { const scroller = scrollerOf(range); return scroller ? Math.abs(middleOf(range) - middleOf(scroller)) : Infinity; };
    return ranges.reduce((a, b) => off(b) < off(a) ? b : a);
  }
}

export const partIn = (row: Element, part: string) => [...row.querySelectorAll<HTMLElement>(`[data-part="${CSS.escape(part)}"]`)].find(reachable);

/** What stands for a part whose words are not drawn: the part itself, or the nearest thing it belongs to. */
export function nearest(row: Element, part: string): HTMLElement | undefined {
  for (let name = part; name; name = name.slice(0, Math.max(0, name.lastIndexOf("/")))) {
    const node = partIn(row, name);
    if (node) return node;
  }
}

/** A long code reader draws only what is in its view, so it is moved to about where the line stands. */
export function drawNear(row: Element, { part, line, lines }: Sought) {
  const scroller = row.querySelector<HTMLElement>(`[data-part="${CSS.escape(part)}"] .du-developer-block-reader .du-developer-scroller`);
  if (scroller) scroller.scrollTop = scroller.scrollHeight * line / lines - scroller.clientHeight / 2;
}

/** Everything between a place and the view that hides it is moved or opened up. Gives back the way to put it as it was. */
export function uncover(target: Range | Element, view: Element): () => void {
  const uncut: Element[] = [];
  for (let node = target instanceof Range ? target.startContainer.parentElement : target.parentElement; node && node !== view; node = node.parentElement) {
    const tall = node.scrollHeight > node.clientHeight + 1, wide = node.scrollWidth > node.clientWidth + 1;
    if (!tall && !wide) continue;
    const { overflowX, overflowY, textOverflow, webkitLineClamp } = getComputedStyle(node), box = firstRect(target), frame = node.getBoundingClientRect();
    if (tall && /auto|scroll/.test(overflowY) && (box.top < frame.top + 8 || box.bottom > frame.bottom - 8)) node.scrollTop += box.top - frame.top - (node.clientHeight - box.height) * .4;
    if (wide && /auto|scroll/.test(overflowX) && (box.left < frame.left || box.right > frame.right)) node.scrollLeft += box.left - frame.left - node.clientWidth * .3;
    if (textOverflow === "ellipsis" && wide && box.right > frame.right - 12 || webkitLineClamp !== "none" && tall && box.bottom > frame.bottom) { node.setAttribute("data-uncut", ""); uncut.push(node); }
  }
  return () => { for (const node of uncut) node.removeAttribute("data-uncut"); };
}

export const paintFound = (range: Range) => paint("du-conversation-found", [range]);

/** Which entry reaches the lower edge of the view: the reader has seen everything down to it. */
export function readTo(view: Element | null | undefined): string | undefined {
  const rows = view?.querySelector('[role="feed"]')?.children;
  return view && rows?.length ? (rows[reaching(rows, view.getBoundingClientRect().bottom - 24)] as HTMLElement).dataset.entry : undefined;
}

export interface Painting { again: () => void; stop: () => void }

/**
 * Keeps the words marked in what is on screen, and nowhere else. A row is read once and again only when it changes,
 * so neither a long conversation nor an answer that is being written makes the whole of it be read over.
 */
export function keepPainted(view: Element, query: string, has: (entry: string) => boolean, now: () => Sought | undefined): Painting {
  const wanted = fold(query.trim()), read = new Map<Element, Range[]>();
  let told: { at: Sought; row: Element; range?: Range } | undefined;
  let frame = 0, shown: Range[] = [], current: Range | undefined, undo = [() => {}];
  const same = (a: Range | undefined, b: Range | undefined) => a === b || !!a && !!b && a.startContainer === b.startContainer && a.startOffset === b.startOffset && a.endContainer === b.endContainer && a.endOffset === b.endOffset;
  const draw = () => {
    frame = 0;
    const rows = view.querySelector('[role="feed"]')?.children, box = view.getBoundingClientRect(), out: Range[] = [], at = now();
    let mine: Range | undefined;
    if (rows?.length && wanted) for (let n = reaching(rows, box.top - 160); n < rows.length; n++) {
      const row = rows[n] as HTMLElement, id = row.dataset.entry!;
      if (row.getBoundingClientRect().top > box.bottom + 160) break;
      if (!has(id)) continue;
      let ranges = read.get(row);
      if (!ranges) read.set(row, ranges = rangesIn(row, wanted));
      if (at?.entry === id && at.text) { if (told?.at !== at || told.row !== row) told = { at, row, range: locate(row, at) }; mine = told.range; }
      out.push(...ranges);
    }
    if (same(mine, current) && out.length === shown.length && out.every((range, n) => range === shown[n])) return;
    for (const back of undo) back();
    shown = out;
    current = mine;
    undo = [paint("du-conversation-find", out.filter(range => !same(range, mine))), ...mine ? [paintFound(mine)] : []];
  };
  const later = () => { frame ||= requestAnimationFrame(draw); };
  const watch = new MutationObserver(all => {
    for (const { target } of all) { const row = (target instanceof Element ? target : target.parentElement)?.closest("[data-entry]"); if (row) read.delete(row); else read.clear(); if (!row || row === told?.row) told = undefined; }
    later();
  });
  watch.observe(view, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ["inert"] });
  view.addEventListener("scroll", later, { passive: true });
  later();
  return { again: later, stop: () => { cancelAnimationFrame(frame); watch.disconnect(); view.removeEventListener("scroll", later); for (const back of undo) back(); } };
}
