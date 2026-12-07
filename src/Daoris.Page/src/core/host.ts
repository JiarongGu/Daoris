import { getBridge, useShenoraEvent } from "@shenora/react";
import { useEffect, useState } from "react";
import type { FaultRequest, GotoMsg } from "../gen/contract.ts";
import { now } from "./clock.ts";
import { go } from "./router.ts";
import { Silence } from "./silence.ts";
import { short } from "./translate.ts";

/// The page's one line to the host, whose requests and events all pass here, so the page can tell a host that has stopped answering (`silence.ts`) and say so.
export const module = "VIEWS";
/// 15 s is three missed 5-second beats, inside the bridge's 30-second timeout, so a host that stopped is said before any one request times out.
const silence = new Silence(15_000);
const beat = 5_000;   // how often the page asks the host the one cheap question, so a host that stopped is noticed while the owner is idle
let asked = 0;

/// A request to the Views module. A refusal is an answer (the host is there); only a call the bridge gave up on (`TIMEOUT`) is not.
export function ask<Data, Payload>(type: string, payload: Payload): Promise<Data> {
  const id = ++asked;
  silence.asked(id, now());
  return Promise.resolve().then(() => getBridge().invoke<Data, Payload>(module, type, { payload })).then(
    (data) => { silence.answered(id, now()); return data; },
    (fault: unknown) => {
      if ((fault as { code?: unknown } | null)?.code === "TIMEOUT") silence.gaveUp(id);   // the bridge gave up: the request no longer waits
      else silence.answered(id, now());
      throw fault;
    },
  );
}

/// An event came from the host.
export function heard(): void {
  silence.heard(now());
}

export type Said = { silent: false } | { silent: true; when: string | undefined };

function read(): Said {
  const state = silence.state(now());
  return state.silent ? { silent: true, when: state.lastHeard === undefined ? undefined : short(new Date(state.lastHeard).toISOString()) } : { silent: false };
}

/// Whether the host is answering now, read each second; `when` is the time of the last thing it said, as the reader's language writes it.
export function useHost(): Said {
  const [said, setSaid] = useState<Said>(read);
  useEffect(() => {
    const tick = () => setSaid((was) => { const now = read(); return JSON.stringify(now) === JSON.stringify(was) ? was : now; });
    const timer = setInterval(tick, 1_000);
    return () => clearInterval(timer);
  }, []);
  return said;
}

/// The page's heartbeat: the one cheap question every few seconds, which is how the page learns the host has stopped answering. Whether the window is in front is the desktop's to
/// know and tell the host; the page says nothing of it.
export function useLook(): void {
  useEffect(() => {
    const look = () => { void ask<unknown, Record<string, never>>("LOOK", {}).catch(() => undefined); };
    look();
    const timer = setInterval(look, beat);
    return () => clearInterval(timer);
  }, []);
}

/// A click on a notice outside the window, which the host passes on as a place to open.
export function useGoto(): void {
  useShenoraEvent<GotoMsg>(module, "GOTO", (told) => { heard(); go(told.place); });
}

/// The page stopped: what it says goes to the host's log, where an agent can read it. Nothing waits on it and a host that does not answer changes nothing.
export function reportFault(message: string, stack: string): void {
  void ask<unknown, FaultRequest>("FAULT", { message, stack }).catch(() => undefined);
}
