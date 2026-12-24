import { useLayoutEffect, useMemo } from "react";
import { TerminalReading, useTerminalReading } from "@daoris/ui/developer";
import type { Row, Signal, Words } from "../gen/views.ts";

/// A command this terminal has run while the page was open, with its output still to be read.
export type Ran = { operation: string; command: string; state?: Words; signal?: Signal; problem?: string; reading: TerminalReading };

// The host keeps the latest command of a session. The page keeps those it has seen, and the lines typed, for as long as it is open.
const visits = new Map<string, { runs: Ran[]; typed: string[] }>();
function visit(id: string) {
  const known = visits.get(id) ?? { runs: [], typed: [] };
  visits.set(id, known);
  return known;
}

/// The reading of a terminal's present command, and the ones before it, latest first. Its output comes with the row, as the host watches it.
export function useRuns({ id, terminal, state, signal, text }: Row): { reading: TerminalReading; earlier: Ran[] } {
  const { runs } = visit(id), operation = terminal?.operation;
  const kept = useMemo(() => runs.find(run => run.operation === operation)?.reading ?? new TerminalReading(), [runs, operation]);
  const reading = useTerminalReading({ text: text ?? "", start: terminal?.start }, undefined, kept);
  useLayoutEffect(() => {
    if (!terminal) return;
    const run = { operation: terminal.operation, command: terminal.command, state, signal, problem: terminal.problem, reading };
    const at = runs.findIndex(known => known.operation === terminal.operation);
    if (at < 0) runs.push(run);
    else runs[at] = run;
    if (runs.length > 12) runs.shift();
  }, [runs, terminal, state, signal, reading]);
  return { reading, earlier: runs.filter(run => run.operation !== operation).reverse() };
}

/// The lines typed here before, oldest first, and how one more joins them.
export function typedLines(id: string): { lines: readonly string[]; remember: (line: string) => void } {
  const { typed } = visit(id);
  return {
    lines: typed,
    remember(line) {
      if (line.trim() && typed.at(-1) !== line) typed.push(line);
      if (typed.length > 200) typed.shift();
    },
  };
}
