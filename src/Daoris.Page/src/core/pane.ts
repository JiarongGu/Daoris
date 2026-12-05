/// How many rows a pane shows before it folds the rest behind *Show more*.
export const FOLD = 5;

/// The least the panel is dragged to, and what the pane beside it is always left (Orca's two limits).
export const MIN_PANEL = 220, LEAVE_PANE = 320;

/// How many of a pane's rows show: five, or all of them once the owner has opened the fold.
export const rowsShown = (total: number, all: boolean): number => (all ? total : Math.min(total, FOLD));

/// A dragged width kept between the least and what leaves the pane its room beside the side panel (`side`, the width it has now, none where it is hidden); a window too small for both keeps the least.
export const clampWidth = (width: number, whole: number, side: number): number => Math.max(MIN_PANEL, Math.min(width, whole - side - LEAVE_PANE));

/// The pane a kind of place opens on: the one kept for it where that pane is still there, else the first.
export const tabIn = (kept: string | undefined, panes: string[]): string => (kept !== undefined && panes.includes(kept) ? kept : panes[0] ?? "");

/// A drag in progress: the width at the grab plus how far the pointer has gone left of where it grabbed, so the edge stays at the distance from the pointer it was grabbed at (an off-centre grab never jumps), kept between the two limits.
export const draggedWidth = (start: number, startX: number, x: number, whole: number, side: number): number => clampWidth(start + startX - x, whole, side);
