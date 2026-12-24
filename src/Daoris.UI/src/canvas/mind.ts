import { createId } from "./document.ts";
import type { CanvasTone, DropPlacement, Rect, Size } from "./types.ts";

export interface MindTopic {
  id: string;
  text: string;
  /** 主题下面的一行小字。 */
  note?: string;
  tone?: CanvasTone;
  collapsed?: boolean;
  /** 两侧布局时，第一层固定在哪一边。 */
  side?: "left" | "right";
  children: readonly MindTopic[];
}

export type MindDirection = "both" | "right" | "left" | "down";

export type MindSide = "root" | "right" | "left" | "down";

export interface MindPlacement {
  topic: MindTopic;
  rect: Rect;
  depth: number;
  side: MindSide;
  parent: string | null;
  /** 属于第几条主枝，颜色按它分。 */
  branch: number;
}

export const newTopic = (text = ""): MindTopic => ({ id: createId("t"), text, children: [] });

export interface MindLocation {
  topic: MindTopic;
  parent: MindTopic | null;
  index: number;
}

export function findTopic(root: MindTopic, id: string): MindLocation | null {
  const waiting: MindLocation[] = [{ topic: root, parent: null, index: 0 }];
  while (waiting.length > 0) {
    const at = waiting.pop()!;
    if (at.topic.id === id) return at;
    at.topic.children.forEach((topic, index) => waiting.push({ topic, parent: at.topic, index }));
  }
  return null;
}

export const countTopics = (topic: MindTopic): number =>
  topic.children.reduce((sum, child) => sum + 1 + countTopics(child), 0);

/** 改一个主题；没有变化就原样返回。 */
export function updateTopic(root: MindTopic, id: string, change: (topic: MindTopic) => MindTopic): MindTopic {
  if (root.id === id) return change(root);
  let changed = false;
  const children = root.children.map((child) => {
    const next = updateTopic(child, id, change);
    if (next !== child) changed = true;
    return next;
  });
  return changed ? { ...root, children } : root;
}

export function insertTopic(root: MindTopic, parent: string, topic: MindTopic, index?: number): MindTopic {
  return updateTopic(root, parent, (owner) => {
    const children = [...owner.children];
    children.splice(index ?? children.length, 0, topic);
    return { ...owner, collapsed: false, children };
  });
}

/** 连同下面的一起删；中心主题删不掉。 */
export function removeTopics(root: MindTopic, ids: ReadonlySet<string>): MindTopic {
  let changed = false;
  const children: MindTopic[] = [];
  for (const child of root.children) {
    if (ids.has(child.id)) {
      changed = true;
      continue;
    }
    const next = removeTopics(child, ids);
    if (next !== child) changed = true;
    children.push(next);
  }
  return changed ? { ...root, children } : root;
}

export const isWithin = (root: MindTopic, ancestor: string, id: string): boolean => {
  const owner = findTopic(root, ancestor);
  return owner !== null && findTopic(owner.topic, id) !== null;
};

/** 搬到另一个主题里面，或排在它前后；搬进自己下面是不行的。 */
export function moveTopic(root: MindTopic, id: string, target: string, placement: DropPlacement): MindTopic {
  if (id === root.id || id === target || isWithin(root, id, target)) return root;
  const from = findTopic(root, id);
  const to = findTopic(root, target);
  if (!from || !to) return root;
  if (placement === "inside" && from.parent?.id === target && from.index === from.parent.children.length - 1) return root;
  const beside = placement === "before" ? to.index - 1 : to.index + 1;
  if (placement !== "inside" && from.parent === to.parent && from.index === beside && from.topic.side === to.topic.side) return root;
  const without = removeTopics(root, new Set([id]));
  // Beside a main branch it takes that branch's side; anywhere else a fixed side means nothing.
  const side = placement === "inside" ? undefined : to.topic.side;
  const topic: MindTopic = from.topic.side === side ? from.topic : { ...from.topic, side };
  if (placement === "inside" || !to.parent) return insertTopic(without, target, topic);
  const index = findTopic(without, target)!.index;
  return insertTopic(without, to.parent.id, topic, placement === "before" ? index : index + 1);
}

export function shiftTopic(root: MindTopic, id: string, by: -1 | 1): MindTopic {
  const at = findTopic(root, id);
  if (!at?.parent) return root;
  const index = at.index + by;
  if (index < 0 || index >= at.parent.children.length) return root;
  return updateTopic(root, at.parent.id, (owner) => {
    const children = [...owner.children];
    children.splice(at.index, 1);
    children.splice(index, 0, at.topic);
    return { ...owner, children };
  });
}

export const copyTopic = (topic: MindTopic): MindTopic => ({
  ...topic,
  id: createId("t"),
  children: topic.children.map(copyTopic),
});

/** 缩进大纲，每层两个空格。 */
export function topicToOutline(topic: MindTopic, depth = 0): string {
  const own = `${"  ".repeat(depth)}${topic.text.replace(/\s*\n\s*/gu, " ")}`;
  return [own, ...topic.children.map((child) => topicToOutline(child, depth + 1))].join("\n");
}

/** 认空格和制表符的缩进，也认 Markdown 的列表与标题记号。 */
export function outlineToTopics(text: string): MindTopic[] {
  const top: MindTopic[] = [];
  const open: { indent: number; children: MindTopic[] }[] = [];
  for (const raw of text.split(/\r?\n/u)) {
    if (!raw.trim()) continue;
    const lead = /^[ \t]*/u.exec(raw)![0].replace(/\t/gu, "    ").length;
    const heading = /^\s*(#{1,6})\s+/u.exec(raw);
    const indent = heading ? heading[1].length - 100 : lead;
    const words = raw.trim().replace(/^(?:#{1,6}|[-*+•]|\d+[.、)])\s+/u, "").trim();
    if (!words) continue;
    while (open.length > 0 && open[open.length - 1].indent >= indent) open.pop();
    const children: MindTopic[] = [];
    (open.at(-1)?.children ?? top).push({ id: createId("t"), text: words, children });
    open.push({ indent, children });
  }
  return top;
}

export interface MindLayoutOptions {
  direction?: MindDirection;
  /** 父与子之间。 */
  levelGap?: number;
  /** 同级之间。 */
  siblingGap?: number;
}

export function layoutMind(root: MindTopic, sizeOf: (topic: MindTopic, depth: number) => Size, options: MindLayoutOptions = {}): MindPlacement[] {
  const { direction = "both", levelGap = 56, siblingGap = 14 } = options;
  const down = direction === "down";
  const main = (size: Size) => down ? size.height : size.width;
  const cross = (size: Size) => down ? size.width : size.height;
  const shown = (topic: MindTopic) => topic.collapsed ? [] : topic.children;
  // A main branch gets more air than a leaf.
  const gapAt = (depth: number) => depth <= 1 ? siblingGap * 1.7 : siblingGap;

  const spans = new Map<string, number>();
  const measure = (topic: MindTopic, depth: number): number => {
    const children = shown(topic);
    const total = children.reduce((sum, child) => sum + measure(child, depth + 1), 0)
      + Math.max(0, children.length - 1) * gapAt(depth + 1);
    const span = Math.max(cross(sizeOf(topic, depth)), total);
    spans.set(topic.id, span);
    return span;
  };
  measure(root, 0);

  const placed: MindPlacement[] = [];
  const spread = (
    children: readonly { topic: MindTopic; branch: number }[], parent: MindPlacement, side: Exclude<MindSide, "root">,
  ) => {
    const depth = parent.depth + 1;
    const total = children.reduce((sum, { topic }) => sum + spans.get(topic.id)!, 0) + Math.max(0, children.length - 1) * gapAt(depth);
    const box = parent.rect;
    let at = (down ? box.x + box.width / 2 : box.y + box.height / 2) - total / 2;
    for (const { topic, branch } of children) {
      const size = sizeOf(topic, depth);
      const span = spans.get(topic.id)!;
      const crossAt = at + (span - cross(size)) / 2;
      const mainAt = down ? box.y + box.height + levelGap
        : side === "left" ? box.x - levelGap - main(size) : box.x + box.width + levelGap;
      const placement: MindPlacement = {
        topic, depth, side, branch, parent: parent.topic.id,
        rect: down ? { ...size, x: crossAt, y: mainAt } : { ...size, x: mainAt, y: crossAt },
      };
      placed.push(placement);
      spread(shown(topic).map((child) => ({ topic: child, branch })), placement, side);
      at += span + gapAt(depth);
    }
  };

  const size = sizeOf(root, 0);
  const center: MindPlacement = {
    topic: root, depth: 0, side: "root", parent: null, branch: -1,
    rect: { ...size, x: -size.width / 2, y: -size.height / 2 },
  };
  placed.push(center);
  const branches = shown(root).map((topic, branch) => ({ topic, branch }));
  if (direction !== "both") {
    spread(branches, center, direction);
    return placed;
  }
  const right: typeof branches = [];
  const left: typeof branches = [];
  const half = branches.reduce((sum, { topic }) => sum + spans.get(topic.id)!, 0) / 2;
  let taken = 0;
  for (const branch of branches) {
    const goes = branch.topic.side ?? (taken < half - 1 || right.length === 0 ? "right" : "left");
    (goes === "right" ? right : left).push(branch);
    if (goes === "right") taken += spans.get(branch.topic.id)!;
  }
  spread(right, center, "right");
  spread(left, center, "left");
  return placed;
}
