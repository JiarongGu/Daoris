import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import type { Act } from "../gen/contract.ts";
import { say, ui } from "../core/translate.ts";
import { Button } from "../atoms/button.tsx";

const holdMs = 900;

/// A row's act as a button. An act the row marks irreversible takes a held press (pointer or Space or Enter held for a moment, a ring filling), so a stray
/// touch never answers; any other is one press. `press` runs once; the button waits until it settles.
export function ActButton({ act, primary, press }: { act: Act; primary: boolean; press: () => Promise<void> }) {
  const [sending, setSending] = useState(false);
  const [holding, setHolding] = useState(false);
  const timer = useRef<number | undefined>(undefined);

  const send = async () => {
    if (sending) return;
    setSending(true);
    try { await press(); } finally { setSending(false); }
  };
  const stop = () => {
    window.clearTimeout(timer.current);
    timer.current = undefined;
    setHolding(false);
  };
  const start = () => {
    if (timer.current !== undefined || sending) return;
    setHolding(true);
    timer.current = window.setTimeout(() => { stop(); void send(); }, holdMs);
  };
  useEffect(() => stop, []);

  const held = act.confirm
    ? {
        onPointerDown: start, onPointerUp: stop, onPointerLeave: stop, onPointerCancel: stop, onBlur: stop,
        onKeyDown: (e: KeyboardEvent) => { if (e.key === " " || e.key === "Enter") { e.preventDefault(); if (!e.repeat) start(); } },
        onKeyUp: (e: KeyboardEvent) => { if (e.key === " " || e.key === "Enter") stop(); },
      }
    : { onClick: () => void send() };
  return <Button kind={primary ? "primary" : "quiet"} holding={holding} disabled={sending} title={sending ? ui("act.sending") : act.confirm ? ui("act.hold") : ""} {...held}>{say(act.label)}</Button>;
}
