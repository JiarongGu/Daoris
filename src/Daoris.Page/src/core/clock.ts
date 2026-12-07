let held: number | undefined;

/// The page's one clock, for display alone (how long ago, how long is left, whether an instant is today, when the host last answered): no other file reads the time.
export function now(): number {
  return held ?? Date.now();
}

/// Holds the clock at one instant, so what is drawn from it holds still: the gallery's, never the window's.
export function holdClock(iso: string): void {
  held = Date.parse(iso);
}
