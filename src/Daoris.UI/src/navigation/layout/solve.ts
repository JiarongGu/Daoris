/** The arithmetic of a row of panes: what each gets, and what a dragged line does to them. No page is needed to know it. */

export interface PaneSpec {
  id: string;
  min: number;
  max: number;
  /** Its size before anyone moved a line. Null: it starts with an even part of what is left. */
  initial: number | null;
  /** Takes up what the others leave, and gives way first when the window narrows. */
  grow: boolean;
  collapsible: boolean;
  /** What is left of it when it is folded away. */
  rail: number;
}
export interface SplitLayout { sizes: Record<string, number>; collapsed: readonly string[] }

interface Share { weight: number; min: number; max: number }

/** Divides an amount by weight, giving none less than its least or more than its most while that can be helped. */
export function share(amount: number, parts: readonly Share[]): number[] {
  const out = parts.map(() => 0), open = new Set(parts.map((_, at) => at));
  let left = amount;
  while (open.size) {
    const weight = [...open].reduce((sum, at) => sum + parts[at]!.weight, 0);
    let over = 0;
    const tried = [...open].map(at => {
      const part = parts[at]!, wanted = weight > 0 ? left * part.weight / weight : left / open.size, given = Math.min(Math.max(wanted, part.min), part.max);
      over += given - wanted;
      return { at, wanted, given };
    });
    // Those held at the end that decides are settled, and the rest is divided again.
    const settled = tried.filter(({ wanted, given }) => Math.abs(over) < .01 || (over > 0 ? given > wanted : given < wanted));
    for (const { at, given } of settled) { out[at] = given; left -= given; open.delete(at); }
    if (!settled.length) break;
  }
  return out;
}

/** The size of each pane in a row this long. */
export function solve(total: number, specs: readonly PaneSpec[], layout: SplitLayout): number[] {
  const folded = specs.map(spec => layout.collapsed.includes(spec.id));
  const even = total / Math.max(specs.length, 1);
  const wanted = specs.map((spec, at) => folded[at] ? spec.rail : Math.min(Math.max(layout.sizes[spec.id] ?? spec.initial ?? even, spec.min), spec.max));
  const growing = specs.map((spec, at) => spec.grow && !folded[at]);
  const rest = total - wanted.reduce((sum, size, at) => sum + (growing[at] ? 0 : size), 0);
  const parts = specs.map((spec, at) => ({ at, weight: layout.sizes[spec.id] || spec.initial || even, min: spec.min, max: spec.max })).filter(({ at }) => growing[at]);
  share(Math.max(rest, 0), parts).forEach((size, i) => { wanted[parts[i]!.at] = size; });

  let short = wanted.reduce((sum, size) => sum + size, 0) - total;
  // Too little room: the fixed panes give way from the last to the first, down to their least.
  for (let at = specs.length - 1; at >= 0 && short > .01; at--) {
    if (folded[at] || growing[at]) continue;
    const gives = Math.min(short, wanted[at]! - specs[at]!.min);
    wanted[at]! -= gives;
    short -= gives;
  }
  // Still too little: everything shrinks alike, so nothing is pushed out of sight.
  if (short > .01) {
    const sum = wanted.reduce((all, size) => all + size, 0);
    return wanted.map(size => sum ? size * total / sum : 0);
  }
  // Room left over goes to the last pane that is open, whatever its most.
  if (short < -.01) {
    const at = growing.lastIndexOf(true) >= 0 ? growing.lastIndexOf(true) : folded.lastIndexOf(false);
    if (at >= 0) wanted[at]! -= short;
  }
  return wanted;
}

/**
 * Moves the line after pane `line` by `delta`, from the sizes the drag began with. The pane it runs into gives way first, then the ones behind
 * it. A pane that can fold does so once the line is half way through its least size, and unfolds the same way.
 */
export function drag(from: readonly number[], specs: readonly PaneSpec[], collapsed: readonly string[], line: number, delta: number): { sizes: number[]; collapsed: string[] } {
  const sizes = [...from], folded = new Set(collapsed);
  const behind = (on: boolean) => on ? specs.map((_, at) => at).filter(at => at > line) : specs.map((_, at) => at).filter(at => at <= line).reverse();
  const giving = behind(delta > 0), taking = behind(delta < 0);
  let want = Math.abs(delta);

  // The nearest pane that takes, when it is folded, opens only once the line has gone far enough.
  const near = taking[0], nearSpec = near === undefined ? undefined : specs[near];
  if (near !== undefined && nearSpec && folded.has(nearSpec.id)) {
    if (want < (nearSpec.min - nearSpec.rail) / 2) return { sizes, collapsed: [...folded] };
    folded.delete(nearSpec.id);
    want = Math.max(want, nearSpec.min - nearSpec.rail);
  }

  // No more is freed than the other side can take in.
  const room = taking.reduce((sum, at) => sum + (folded.has(specs[at]!.id) ? 0 : Math.max(specs[at]!.max - sizes[at]!, 0)), 0), reach = want;
  want = Math.min(want, room);
  let freed = 0;
  for (const at of giving) {
    if (reach - freed <= .01) break;
    const spec = specs[at]!, now = sizes[at]!;
    if (folded.has(spec.id)) continue;
    const gives = Math.min(Math.max(want - freed, 0), Math.max(now - spec.min, 0));
    sizes[at] = now - gives;
    freed += gives;
    // Only the pane at the line folds. One further on would go without having been touched.
    if (at === giving[0] && spec.collapsible && reach - freed > (spec.min - spec.rail) / 2 && room >= now - spec.rail) {
      freed += sizes[at]! - spec.rail;
      sizes[at] = spec.rail;
      folded.add(spec.id);
    }
  }

  let left = freed;
  for (const at of taking) {
    if (left <= .01) break;
    const spec = specs[at]!;
    if (folded.has(spec.id)) continue;
    const takes = Math.min(left, Math.max(spec.max - sizes[at]!, 0));
    sizes[at]! += takes;
    left -= takes;
  }
  // Nobody could take the rest: it goes back where it came from.
  for (const at of giving) {
    if (left <= .01) break;
    if (folded.has(specs[at]!.id)) continue;
    const back = Math.min(left, from[at]! - sizes[at]!);
    sizes[at]! += back;
    left -= back;
  }
  if (left > .01) { const open = giving.find(at => !folded.has(specs[at]!.id)) ?? taking[0]; if (open !== undefined) sizes[open]! += left; }
  return { sizes, collapsed: [...folded] };
}
