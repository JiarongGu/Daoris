import type { ContextAside, ContextShare, ContextUsage, Hue } from "@daoris/ui/context";
import type { Brought, ContextEntry, ContextReply } from "../gen/views.ts";
import { firstLine, setupOf, type Counted, type Filling } from "../core/context.ts";
import { partLabel } from "../core/settings.ts";
import { say, ui } from "../core/translate.ts";

const counts = {
  estimate: "context.count.local", provider: "context.count.provider", "provider and estimate": "context.count.mixed",
} as const;

export const countedBy = (entry: ContextEntry) => ui(counts[entry.sizeSource]);

const names: Record<string, () => string> = { setting: () => ui("context.setting"), request: () => ui("context.request"), said: () => ui("context.said"),
  text: () => ui("context.fill.text"), runtime: () => ui("context.fill.runtime") };
const hues: Record<string, Hue> = { setting: 2, request: 8, said: 1, text: 6, result: 5, thought: 7, summary: 3, runtime: 4 };
// One short line stands in the list in full already, so there is nothing more to open.
export function covers(entry: ContextEntry) {
  if (!entry.standsFor?.length) return undefined;
  const ranges = entry.standsFor.map(({ first, last }) => first === last ? String(first) : `${first}–${last}`);
  return ui("context.covered", { ranges: ranges.join(", ") });
}

function more(entry: ContextEntry) {
  const source = covers(entry), text = entry.text;
  if (source) return source + "\n\n" + text;
  return text.trim().length > 40 || text.trim() !== firstLine(text) ? text : undefined;
}
const placed = ({ from, detail }: Brought) => [say({ key: "context.setup." + from }), detail].filter(Boolean).join(" · ");

// The display can put familiar names in the reader's language without interpreting any driver's protocol or changing its numbers.
const labels = new Map<string, Parameters<typeof ui>[0]>([
  ["Messages", "context.fill.messages"], ["System prompt", "context.fill.prompt"], ["System tools", "context.fill.systemTools"],
  ["MCP tools", "context.fill.mcpTools"], ["MCP server instructions", "context.fill.servers"], ["Tool definitions", "context.fill.definitions"],
  ["Tool results", "context.fill.results"], ["Skills", "context.fill.skills"], ["Memory files", "context.fill.memory"],
]);

function drawn({ id, name, tokens, place }: Counted): ContextShare {
  // What is loaded on demand stands under a heading that says so already.
  const plain = name.replace(/ \(deferred\)$/, ""), key = labels.get(plain), label = key ? ui(key) : plain;
  return { id, label, description: label === name ? undefined : name, tokens, hue: place % 8 + 1 as Hue };
}

/// What fills a window as the panel beside the model and the pane at the side draw it. Where the maker told its parts, they are drawn with the maker's
/// figures, and the conversation's contents stand apart as an estimate. Where it told a total alone, the estimates are the parts.
export function detailOf(filling?: Filling, reply?: ContextReply): ContextUsage | undefined {
  if (!filling) return undefined;
  const { total, estimated, summed, limit, reserved, compactAt, parts, later, groups } = filling;
  const contents = groups.map(({ kind, entries, size }): ContextShare => ({ id: kind, label: names[kind]?.() ?? say(entries[0]!.words), hue: hues[kind], tokens: size, count: entries.length,
    parts: entries.map(entry => ({ id: String(entry.n), label: firstLine(entry.text) || ui("materials.empty"), tokens: entry.size, detail: countedBy(entry), text: more(entry) })) }));
  return {
    total: summed ? undefined : total, measured: total === undefined ? undefined : estimated ? "estimate" : "provider", partial: estimated, limit, reserved, compactAt,
    split: parts.length ? "provider" : "estimate", shares: parts.length ? parts.map(drawn) : contents, contents: parts.length ? contents : undefined, deferred: later.map(drawn),
    // What the agent's own program brought along, by name. Nobody counts each thing in it.
    uncounted: setupOf(reply?.runs).here.map(({ part, items }) => ({ id: part, label: partLabel(part), items: items.map((item, i) => ({ id: String(i), label: item.name, detail: placed(item) })) })),
  };
}

/// The reported model and effort are evidence of work. Neither the role nor the startup prediction can fill in a missing level.
export function windowLines(reading?: Filling): ContextAside["lines"] {
  const { ran, expects, windowSource } = reading ?? {}, actual = [ran?.model, ran?.effort].filter(Boolean).join(" · ");
  const opening = [expects?.model, expects?.effort].filter(Boolean).join(" · ");
  return [
    ...opening && opening !== actual ? [{ id: "opening", label: ui("context.opening"), value: opening }] : [],
    ...actual ? [{ id: "ran", label: ui("context.actual"), value: actual }] : [],
    ...windowSource ? [{ id: "source", label: ui("context.capacity"), value: ui(`context.capacity.${windowSource}`) }] : [],
  ];
}

/// The room made here, the last first. One that failed made none, so it is told as that and not by the step it did not finish.
export const cutsOf = (reply?: ContextReply): ContextAside["lines"] => (reply?.cuts ?? []).map(({ turn, step, entries, failed }, i) => ({ id: String(i),
  label: ui("views.turn", { number: String(turn) }) + " · " + say(failed ? { key: "views.compact.failed" } : step),
  note: failed ?? ui("context.cut.entries", { number: String(entries) }), tone: failed ? "warning" as const : undefined })).reverse();
