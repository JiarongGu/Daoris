import { find } from "../core/search";
import type { Command } from "./registry";

export interface Hit { command: Command; score: number; ranges: readonly (readonly [number, number])[] }

/** The commands that answer to what was typed, best first. A name says more than another word for it, and that more than its group's name with its own. */
export function ranked(query: string, commands: readonly Command[]): Hit[] {
  if (!query) return commands.map(command => ({ command, score: 0, ranges: [] }));
  const hits: Hit[] = [];
  for (const command of commands) {
    const name = find(query, command.title);
    let best: Hit | null = name && { command, score: name.score + 20, ranges: name.ranges };
    for (const word of command.keywords ?? []) { const hit = find(query, word); if (hit && (!best || hit.score > best.score)) best = { command, score: hit.score, ranges: name?.ranges ?? [] }; }
    if (!best && command.group) { const hit = find(query, `${command.group} ${command.title}`); if (hit) best = { command, score: hit.score - 30, ranges: [] }; }
    // What cannot be done now is still found, after what can.
    if (best) hits.push(command.disabled ? { ...best, score: best.score - 60 } : best);
  }
  // Two as good keep the order they were named in.
  return hits.map((hit, at) => ({ hit, at })).sort((a, b) => b.hit.score - a.hit.score || a.at - b.at).map(({ hit }) => hit);
}
