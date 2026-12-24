/** 把一项滚进它所在的列表里看得见的地方。只动这个列表，不像 scrollIntoView 那样连外面的页面一起滚走。 */
export function revealWithin(box: HTMLElement | null | undefined, item: Element | null | undefined): void {
  if (!box || !item) return;
  const outer = box.getBoundingClientRect();
  const inner = item.getBoundingClientRect();
  const shift = (start: number, end: number, from: number, to: number) => (start < from ? start - from : end > to ? Math.min(end - to, start - from) : 0);
  const left = shift(inner.left, inner.right, outer.left, outer.right);
  const top = shift(inner.top, inner.bottom, outer.top, outer.bottom);
  if (left) box.scrollLeft += left;
  if (top) box.scrollTop += top;
}
