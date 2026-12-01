import { getBridge, useShenoraEvent } from "@shenora/react";
import { useEffect, useState } from "react";
import type { AnnounceMsg, GotoMsg, LookRequest, Wait } from "../gen/contract.ts";
import { go } from "./router.ts";
import { Silence } from "./silence.ts";
import { short } from "./translate.ts";

/// The page's one line to the host, whose requests and events all pass here, so the page can tell a host that has stopped answering (`silence.ts`) and say so.
export const module = "VIEWS";
const silence = new Silence(15_000);
const beat = 5_000;   // how often the page asks the host the one cheap question, so a host that stopped is noticed while the owner is idle
let asked = 0;

/// A request to the Views module. A refusal is an answer (the host is there); only a call the bridge gave up on (`TIMEOUT`) is not.
export function ask<Data, Payload>(type: string, payload: Payload): Promise<Data> {
  const id = ++asked;
  silence.asked(id, Date.now());
  return Promise.resolve().then(() => getBridge().invoke<Data, Payload>(module, type, { payload })).then(
    (data) => { silence.answered(id, Date.now()); return data; },
    (fault: unknown) => {
      if ((fault as { code?: unknown } | null)?.code !== "TIMEOUT") silence.answered(id, Date.now());
      throw fault;
    },
  );
}

/// An event came from the host.
export function heard(): void {
  silence.heard(Date.now());
}

export type Said = { silent: false } | { silent: true; when: string | undefined };

function read(): Said {
  const now = silence.state(Date.now());
  return now.silent ? { silent: true, when: now.lastHeard === undefined ? undefined : short(new Date(now.lastHeard).toISOString()) } : { silent: false };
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

/// Tells the host whether the window is in front (as its focus and visibility say) when that moves and every few seconds, which is also how the page learns the host has
/// stopped answering. The host judges what that means: whether a wait is noticed outside the window, and whether it is shown.
export function useLook(): void {
  useEffect(() => {
    const look = () => { void ask<unknown, LookRequest>("LOOK", { front: document.hasFocus() && document.visibilityState === "visible" }).catch(() => undefined); };
    look();
    const timer = setInterval(look, beat);
    for (const name of ["focus", "blur"]) addEventListener(name, look);
    document.addEventListener("visibilitychange", look);
    return () => {
      clearInterval(timer);
      for (const name of ["focus", "blur"]) removeEventListener(name, look);
      document.removeEventListener("visibilitychange", look);
    };
  }, []);
}

/// The waits on the owner not yet shown, as the host tells them whenever the list changes; and a click on a notice outside the window, which the host passes on as a place to open.
export function useAnnounced(): Wait[] {
  const [waits, setWaits] = useState<Wait[]>([]);
  useShenoraEvent<AnnounceMsg>(module, "ANNOUNCE", (told) => { heard(); setWaits(told.waits); });
  useShenoraEvent<GotoMsg>(module, "GOTO", (told) => { heard(); go(told.place); });
  return waits;
}
