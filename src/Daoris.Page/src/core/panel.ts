import { useEffect, useState } from "react";
import { tabIn } from "./pane.ts";
import { usePress, useRow } from "./views.tsx";

/// The three kinds of place that have a panel: a main session, a session and Home (Settings has none).
export type Kind = "main" | "session" | "home";

const panel = "preference/panel";

/// The panel's width in pixels as Views keeps it (the token's default until the owner drags it).
export const useWidth = (): number => useRow(panel)?.figures?.width ?? 400;

/// The width as the one custom property the shell's grid reads.
export function useApplyWidth(): void {
  const width = useWidth();
  useEffect(() => { document.documentElement.style.setProperty("--panel-width", `${width}px`); }, [width]);
}

/// A press that keeps what the owner dragged or picked; a refusal or a lost host changes nothing on screen, and the next rows say what is kept.
function useKeep(): (verb: "width" | "tab", payload: Record<string, string>) => void {
  const row = useRow(panel);
  const press = usePress();
  return (verb, payload) => { void press(panel, verb, row?.version ?? 0, payload).catch(() => undefined); };
}

export function useKeepWidth(): (width: number) => void {
  const keep = useKeep();
  return (width) => keep("width", { value: String(Math.round(width)) });
}

/// Sets the pane a kind of place keeps (the ring's press picks Agents without a tab to press).
export function useKeepTab(): (kind: Kind, pane: string) => void {
  const keep = useKeep();
  return (kind, pane) => keep("tab", { kind, value: pane });
}

/// The pane shown for a kind of place among the `panes` the core sent, and what picks another: the choice stands at once and is kept for the next visit.
export function useTab(kind: Kind, panes: string[]): [string, (pane: string) => void] {
  const kept = useRow(`${panel}/tab/${kind}`)?.class ?? undefined;
  const [picked, setPicked] = useState<string | undefined>(undefined);
  const keep = useKeepTab();
  useEffect(() => { setPicked((now) => (now === kept ? undefined : now)); }, [kept]);   // the pick stands until its own echo arrives (a quick A then B never falls back to A); a ring's pick moves what is kept and clears it
  return [tabIn(picked ?? kept, panes), (pane) => { setPicked(pane); keep(kind, pane); }];
}
