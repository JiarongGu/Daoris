type Point = { x: number; y: number };

/// How far, in CSS px either way, a press on the title strip may travel before it is a drag: Windows' own drag distance by default, which a page cannot read.
export const dragDistance = 4;

/// A press on the strip's own space, as a caption's: it notes where it went down, and the drag begins once the pointer travels past the drag distance with the
/// button held. A still click is nothing, so no move loop swallows a double click's second press; once the drag began, or the button came up, the press is over.
export function captionPress(from: Point): (now: Point & { buttons: number }) => "wait" | "drag" | "end" {
  let over = false;
  return (now) => {
    if (over || (now.buttons & 1) === 0) { over = true; return "end"; }
    if (Math.abs(now.x - from.x) <= dragDistance && Math.abs(now.y - from.y) <= dragDistance) return "wait";
    over = true;
    return "drag";
  };
}
