import type { Act } from "../gen/contract.ts";
import { say, ui } from "../core/translate.ts";
import { button } from "../atoms/button.ts";

const holdMs = 900;

/// A row's act as a button. An act the row marks irreversible takes a held press (pointer or Space or Enter held for a moment, a ring filling),
/// so a stray touch never answers; any other is one press. `press` runs once; the button waits until it settles.
export function actButton(act: Act, primary: boolean, press: () => Promise<void>): HTMLButtonElement {
  const label = say(act.label);
  const control = button(label, primary ? "primary" : "quiet", act.confirm ? ui("act.hold") : "");
  let sending = false;
  const send = async () => {
    if (sending) return;
    sending = true;
    control.disabled = true;
    control.title = ui("act.sending");
    try { await press(); } finally { sending = false; control.disabled = false; control.title = act.confirm ? ui("act.hold") : ""; }
  };
  if (!act.confirm) {
    control.addEventListener("click", send);
    return control;
  }
  let timer: number | undefined;
  const start = () => {
    if (timer !== undefined || sending) return;
    control.classList.add("holding");
    timer = window.setTimeout(() => { timer = undefined; control.classList.remove("holding"); void send(); }, holdMs);
  };
  const stop = () => {
    if (timer !== undefined) window.clearTimeout(timer);
    timer = undefined;
    control.classList.remove("holding");
  };
  control.addEventListener("pointerdown", start);
  for (const end of ["pointerup", "pointerleave", "pointercancel", "blur"]) control.addEventListener(end, stop);
  control.addEventListener("keydown", (e) => { if (e.key === " " || e.key === "Enter") { e.preventDefault(); if (!e.repeat) start(); } });
  control.addEventListener("keyup", (e) => { if (e.key === " " || e.key === "Enter") stop(); });
  return control;
}
