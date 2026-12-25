import type { Repository } from "./types.ts";

export interface RepositoryGraph {
  /** 从最底层的依赖到最上层，同层互不依赖。 */
  levels: Repository[][];
  /** 互相依赖的一组；没有就是空。 */
  cycle: string[];
}

/** 按依赖分层。不认识的依赖略过；有环时照样给出一个能看的排法。 */
export function layerRepositories(repositories: readonly Repository[]): RepositoryGraph {
  const known = new Map(repositories.map((each) => [each.id, each]));
  const depth = new Map<string, number>();
  const path: string[] = [];
  let cycle: string[] = [];
  const visit = (id: string): number => {
    const done = depth.get(id);
    if (done !== undefined) return done;
    const at = path.indexOf(id);
    if (at >= 0) { if (!cycle.length) cycle = path.slice(at); return -1; }
    path.push(id);
    let level = 0;
    for (const use of known.get(id)?.uses ?? []) if (known.has(use)) level = Math.max(level, visit(use) + 1);
    path.pop();
    depth.set(id, level);
    return level;
  };
  const levels: Repository[][] = [];
  for (const each of repositories) (levels[visit(each.id)] ??= []).push(each);
  return { levels: levels.filter(Boolean), cycle };
}

/** 从一个仓库往一头走能到的全部。up 是它依赖的，down 是依赖它的。 */
export function reach(repositories: readonly Repository[], id: string, way: "up" | "down"): Set<string> {
  const found = new Set<string>();
  const queue = [id];
  for (let now = queue.pop(); now !== undefined; now = queue.pop()) {
    const next = way === "up"
      ? repositories.find((each) => each.id === now)?.uses ?? []
      : repositories.filter((each) => each.uses?.includes(now)).map((each) => each.id);
    for (const each of next) if (!found.has(each) && each !== id) { found.add(each); queue.push(each); }
  }
  return found;
}

export interface Block { left: number; right: number; top: number; bottom: number }

/** 从左边一点到右边一点的连线。中间隔着别的仓库时走最近的空当，不从卡片后面穿过。 */
export function route(x1: number, y1: number, x2: number, y2: number, between: readonly Block[] = []): string {
  const curve = (fromX: number, fromY: number, toX: number, toY: number) => { const bend = Math.max(12, (toX - fromX) / 2); return `C${fromX + bend} ${fromY} ${toX - bend} ${toY} ${toX} ${toY}`; };
  const end = x2 - 3;
  if (between.length === 0) return `M${x1} ${y1}${curve(x1, y1, end, y2)}`;
  const gap = 8;
  const free = (y: number) => between.every((block) => y <= block.top - gap || y >= block.bottom + gap);
  const far = (y: number) => Math.abs(y - y1) + Math.abs(y - y2);
  const y = [y1, y2, ...between.flatMap((block) => [block.top - gap, block.bottom + gap])].filter(free).sort((a, b) => far(a) - far(b))[0] ?? y1;
  const left = Math.min(...between.map((block) => block.left));
  const right = Math.max(...between.map((block) => block.right));
  return `M${x1} ${y1}${curve(x1, y1, left, y)}L${right} ${y}${curve(right, y, end, y2)}`;
}
