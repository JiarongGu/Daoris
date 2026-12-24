import type { Row } from "../gen/views.ts";
import { cast, instant, label, say, ui } from "./translate.ts";

type Value = string | number | false | null | undefined;
const fill = (tokens: number, limit?: number) => limit == null ? String(tokens) : `${tokens} / ${limit}`;

/// What the record keeps of a row, as names and values. What was asked for and what was reported stay apart even when the maker reported only one of them:
/// a missing effort never takes the requested one.
export function recordOf(row: Row): [name: string, value: string][] {
  const e = row.evidence, o = e.opening, a = e.entry, w = e.waiting;
  const { move, requested, ran } = e;
  const facts: [string, Value][] = [[ui("record"), e.seq], [ui("re"), e.re]];
  if (e.request) facts.push(
    [ui("sessionId"), e.request.session], [ui("role"), e.request.role], [ui("parent"), e.request.parent?.session],
    [ui("attempt"), e.attemptNumber], [ui("reason"), label(e.reason, e.why)], [ui("output"), e.close?.result ?? label(e.reason, e.close?.failed)],
  );
  if (e.attempt || e.request) facts.push(
    [ui("profile"), e.profileHash], [ui("given"), e.givenHash], [ui("resolved"), cast(e.resolved, e.missingProvider)],
  );
  if (requested || e.missingRequest) facts.push([ui("requested"), cast(requested, e.missingRequest)]);
  if (e.launches) facts.push([ui("launch"), e.launches.join("\n")]);
  if (o) facts.push([ui("views.run", { number: String(o.run) }), label(e.how)],
    [ui("agent"), cast(o.cast)], [ui("pinned"), o.pinned && (o.cast.account ?? ui("views.unreported"))],
    [ui("fill"), fill(e.fill?.live.tokens ?? o.fill, e.fill?.live.window ?? o.limit)]);
  if (e.exit) facts.push([ui("exit"), [label(e.cause), label(e.exitReason, e.exit.reason), e.exit.exit, ...e.exit.lastLines ?? []]
    .filter(value => value != null).join(" · ")]);
  if (e.turn || ran || e.trim && requested) {
    const missing = ui("views.unreported");
    facts.push([ui("actual"), [ran?.provider, ran?.account].filter(Boolean).join(" · ") || missing],
      [ui("model"), ran?.model?.trim() ? ran.model : missing],
      [ui("effort"), ran?.effort?.trim() ? ran.effort : missing],
      [ui("usage"), e.usage?.input != null ? `${e.usage.input} / ${e.usage.output ?? missing}` : missing],
      [ui("usage.cost"), e.usage?.cost ? e.usage.cost.amount + " " + e.usage.cost.currency : missing],
      [ui("end"), e.end && [label(e.endReason, e.end.reason), e.end.detail, label(e.interruptedBy)].filter(Boolean).join(" · ")]);
  }
  if (a) facts.push([ui("kept"), a.kept ?? a.notKept], [ui("reference"), a.reference], [ui("offered"), e.offeredTo],
    [ui("question"), e.question], [ui("delivery"), label(e.delivery, e.answer?.end)]);
  if (e.reading) {
    const { account, quota } = e.reading;
    facts.push([ui("account"), account], [ui("state"), [quota.window, quota.status, quota.utilization, quota.overage].filter(x => x != null).join(" · ")],
      [ui("reset"), quota.resets && instant(quota.resets)]);
  }
  if (e.hit || w) facts.push([ui("account"), e.hit?.account ?? w?.account], [ui("reason"), label(e.waitReason, w?.reason)],
    [ui("reset"), e.hit?.resets ? instant(e.hit.resets) : label(row.missingReset, w?.until && instant(w.until))]);
  if (w && row.attemptAt) facts.push([say(row.attemptAt), instant(w.next)]);
  if (move) facts.push([ui("from"), cast(move.from)], [ui("to"), cast(move.to)], [ui("policy"), label(e.moveReason)]);
  if (e.steps) facts.push([ui("policy"), e.steps.map(say).join(" → ")]);
  if (e.trim) facts.push([ui("reason"), e.trim.failed ?? label(e.trimStep, e.trim.step)],
    [ui("dropped"), e.trim.dropped.map(span => `${span.first}–${span.last}`).join(", ") || undefined]);
  if (e.compaction) facts.push([ui("run"), e.compaction.run], [ui("turn"), e.compaction.turn]);
  return facts.flatMap(([name, value]): [string, string][] => value == null || value === false || value === "" ? [] : [[name, String(value)]]);
}
