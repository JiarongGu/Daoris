import { unionRects } from "./geometry.ts";
import type { RectOf } from "./document.ts";
import type { CanvasDocument, CanvasNodeKinds, Point, Rect } from "./types.ts";

export interface LayerOptions {
  /** 只整理这些；默认全部。 */
  ids?: Iterable<string>;
  direction?: "right" | "down";
  /** 层与层之间。 */
  layerGap?: number;
  /** 同一层里相邻两个之间。 */
  nodeGap?: number;
  kinds?: CanvasNodeKinds;
}

/**
 * 按连线方向一层层排开，返回新的左上角位置。
 * 有环也能排；分区、锁定和隐藏的不参与；整体留在原来的位置。
 */
export function layoutLayers(document: CanvasDocument, rectOf: RectOf, options: LayerOptions = {}): Map<string, Point> {
  const { direction = "right", layerGap = 96, nodeGap = 32, kinds } = options;
  const only = options.ids ? new Set(options.ids) : null;
  const nodes = document.nodes.filter((node) =>
    (!only || only.has(node.id)) && !node.locked && !node.hidden && !kinds?.[node.type]?.container);
  const positions = new Map<string, Point>();
  if (nodes.length === 0) return positions;

  const rects = new Map<string, Rect>(nodes.map((node) => [node.id, rectOf(node)]));
  const next = new Map<string, string[]>(nodes.map((node) => [node.id, []]));
  for (const edge of document.edges) {
    if (edge.source !== edge.target && rects.has(edge.source) && rects.has(edge.target)) next.get(edge.source)!.push(edge.target);
  }

  // Walk once without recursion to drop the edges that close a loop.
  const state = new Map<string, "open" | "done">();
  const finished: string[] = [];
  for (const node of nodes) {
    if (state.has(node.id)) continue;
    const stack: { id: string; at: number }[] = [{ id: node.id, at: 0 }];
    state.set(node.id, "open");
    while (stack.length > 0) {
      const top = stack[stack.length - 1];
      const targets = next.get(top.id)!;
      if (top.at >= targets.length) {
        state.set(top.id, "done");
        finished.push(top.id);
        stack.pop();
        continue;
      }
      const target = targets[top.at];
      if (state.get(target) === "open") {
        targets.splice(top.at, 1);
        continue;
      }
      top.at += 1;
      if (!state.has(target)) {
        state.set(target, "open");
        stack.push({ id: target, at: 0 });
      }
    }
  }

  const rank = new Map<string, number>(nodes.map((node) => [node.id, 0]));
  const before = new Map<string, string[]>(nodes.map((node) => [node.id, []]));
  for (const id of finished.reverse()) {
    for (const target of next.get(id)!) {
      rank.set(target, Math.max(rank.get(target)!, rank.get(id)! + 1));
      before.get(target)!.push(id);
    }
  }
  const layers: string[][] = [];
  for (const node of nodes) (layers[rank.get(node.id)!] ??= []).push(node.id);

  const across = direction === "right";
  const main = (id: string) => across ? rects.get(id)!.width : rects.get(id)!.height;
  const cross = (id: string) => across ? rects.get(id)!.height : rects.get(id)!.width;

  // Order each layer by where its neighbours sit, forward then back.
  const order = new Map<string, number>();
  const number = (layer: readonly string[]) => layer.forEach((id, index) => order.set(id, index));
  layers.forEach(number);
  const sortBy = (layer: string[], neighbours: ReadonlyMap<string, string[]>) => {
    const weight = new Map<string, number>(layer.map((id) => {
      const list = neighbours.get(id)!;
      return [id, list.length === 0 ? order.get(id)! : list.reduce((sum, item) => sum + order.get(item)!, 0) / list.length];
    }));
    layer.sort((a, b) => weight.get(a)! - weight.get(b)!);
    number(layer);
  };
  for (let pass = 0; pass < 4; pass += 1) {
    for (let i = 1; i < layers.length; i += 1) sortBy(layers[i], before);
    for (let i = layers.length - 2; i >= 0; i -= 1) sortBy(layers[i], next);
  }

  const middle = new Map<string, number>();
  let along = 0;
  for (const layer of layers) {
    const wanted = layer.map((id) => {
      const list = before.get(id)!;
      return list.length === 0 ? null : list.reduce((sum, item) => sum + middle.get(item)!, 0) / list.length;
    });
    const placed: number[] = [];
    layer.forEach((id, index) => {
      const low = index === 0 ? -Infinity : placed[index - 1] + cross(layer[index - 1]) / 2 + nodeGap + cross(id) / 2;
      placed.push(Math.max(wanted[index] ?? (index === 0 ? 0 : low), low));
    });
    const targets = wanted.map((value, index) => value ?? (index === 0 && placed.length === 1 ? placed[0] : null));
    const known = targets.flatMap((value, index) => value === null ? [] : [value - placed[index]]);
    const shift = known.length > 0
      ? known.reduce((sum, value) => sum + value, 0) / known.length
      : -(placed[0] + placed[placed.length - 1]) / 2;
    const depth = Math.max(...layer.map(main));
    layer.forEach((id, index) => {
      const center = placed[index] + shift;
      middle.set(id, center);
      const crossAt = center - cross(id) / 2;
      const mainAt = along + (depth - main(id)) / 2;
      positions.set(id, across ? { x: mainAt, y: crossAt } : { x: crossAt, y: mainAt });
    });
    along += depth + layerGap;
  }

  const old = unionRects(rects.values())!;
  const now = unionRects([...positions].map(([id, point]) => ({ ...rects.get(id)!, ...point })))!;
  for (const [id, point] of positions) {
    positions.set(id, { x: Math.round(point.x + old.x - now.x), y: Math.round(point.y + old.y - now.y) });
  }
  return positions;
}
