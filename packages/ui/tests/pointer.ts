// A press, a way and a release, as a hand would make them. For the play of a story.
const frame = () => new Promise(done => requestAnimationFrame(done));

export interface Hand { touch?: boolean; /** How long a finger rests before it moves. */ rest?: number; /** Calls it off instead of letting go. */ escape?: boolean; /** Done half way, while it is held. */ midway?: () => void }

export async function dragBy(node: Element, dx: number, dy: number, { touch, rest, escape, midway }: Hand = {}) {
  const box = node.getBoundingClientRect(), x = box.left + box.width / 2, y = box.top + box.height / 2;
  const send = (to: EventTarget, type: string, share: number) => to.dispatchEvent(new PointerEvent(type, {
    bubbles: true, cancelable: true, isPrimary: true, pointerId: 7, pointerType: touch ? "touch" : "mouse", button: type === "pointermove" ? -1 : 0, buttons: 1, clientX: x + dx * share, clientY: y + dy * share,
  }));
  send(node, "pointerdown", 0);
  if (rest) await new Promise(done => setTimeout(done, rest));
  for (const share of [.25, .5, .75, 1]) { send(node, "pointermove", share); await frame(); if (share === .5 && midway) { midway(); await frame(); } }
  if (escape) window.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true, cancelable: true }));
  send(node, "pointerup", 1);
  await frame();
}
