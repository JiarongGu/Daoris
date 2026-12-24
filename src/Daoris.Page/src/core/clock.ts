let held: number | undefined;

/// The page's one clock, for display alone (how long ago, how long is left, whether an instant is today, when the host last answered): no other file reads the time.
export function now(): number {
  return held ?? Date.now();
}

/// The page's time, or some while before it, written as the host writes an instant. For a host the gallery plays: the window's own rows bring theirs.
export function moment(before = 0): string {
  return new Date(now() - before).toISOString();
}

/// Where the clock is held, if it is, for the independent components, which tell time by a clock of their own.
export const stopped = () => held;

/// Holds the clock at one instant, so what is drawn from it holds still: the gallery's, never the window's.
export function holdClock(iso: string): void {
  held = Date.parse(iso);
}
