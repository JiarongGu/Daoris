import type { ReactNode } from "react";
import { DataPanel, formatDuration, RankBars, SpanTimeline, SplitMeter, TrendChart } from "@daoris/ui/data";
import { formatBytes, formatShare, Text } from "@daoris/ui/foundation";
import type { AdmissionPlace, MachineView, ProgramReading } from "../gen/views.ts";
import { exact, ms, useSamples, type Sample } from "../core/chart.ts";
import { lang, say, ui } from "../core/translate.ts";
import { Time } from "../atoms/time.tsx";

type Load = { memory: number; processors: number };

const size = (value: number) => formatBytes(value, lang), share = (value: number) => formatShare(value, lang);
// What is taken and what is promised keep their colours for both resources.
const taken = 5 as const, held = 1 as const;

/// A machine's memory and processors: what is taken, what admitted work has been promised, and what new work can still have. The three are the reading's
/// own figures subtracted from one another, so together they are always the whole.
export function Capacity({ value: { at, total, available, processors, idle, headroom } }: { value: MachineView }) {
  // Reservations can pass what is free for a moment. Then all of it is promised and none is left.
  const free = Math.min(available, Math.max(0, headroom.memory)), open = Math.min(idle, Math.max(0, headroom.processors));
  const parts = (used: number, kept: number) => [{ key: "used", name: ui("machine.used"), value: used, color: taken }, { key: "held", name: ui("machine.held"), value: kept, color: held }];
  return <DataPanel title={ui("machine.capacity")} note={<Time iso={at} />}>
    <SplitMeter label={ui("machine.ram")} max={total} rest={ui("machine.free")} format={size} parts={parts(total - available, available - free)} />
    <SplitMeter label={ui("machine.cpu")} max={processors} rest={ui("machine.free")} format={exact} parts={parts(Math.max(0, processors - idle), idle - open)} />
  </DataPanel>;
}

/// The shares of memory and processors in use, one for each reading that came. Kept by the view, so one failed reading loses none of the others.
export const useLoadSamples = (value?: MachineView) => useSamples<Load>(value && {
  memory: value.total > 0 ? (value.total - value.available) / value.total : 0,
  processors: value.processors > 0 ? Math.max(0, value.processors - value.idle) / value.processors : 0,
}, value?.at);

/// How the two moved while the view has been open. It begins with the first reading and draws none for the time before; a pause in the readings is a gap.
export function LoadHistory({ samples }: { samples: readonly Sample<Load>[] }) {
  return samples.length > 0 && <DataPanel title={ui("machine.trend")} note={ui("machine.trendNote")} switchable>
    <TrendChart label={ui("machine.trend")} x={samples.map(({ at }) => at)} curve="linear" zero max={1} gap={10_000} format={share} height={150} series={[
      { key: "memory", name: ui("machine.ram"), color: taken, values: samples.map(({ value }) => value.memory) },
      { key: "processors", name: ui("machine.cpu"), color: held, values: samples.map(({ value }) => value.processors) },
    ]} />
  </DataPanel>;
}

/// What each piece of work holds, with a mark at what it was expected to need, all on one scale per resource. One still queued holds nothing yet. `who`
/// names the agent it is for, once for each.
export function Admissions({ places, who }: { places: readonly AdmissionPlace[]; who: (session: string) => ReactNode }) {
  const bars = (key: "memory" | "processors", format: (value: number) => string) => <RankBars keepOrder label={ui("machine.places") + " · " + ui(key === "memory" ? "machine.ram" : "machine.cpu")}
    beforeName={ui("machine.estimate")} limit={places.length} items={places.map((place, i) => ({
      key: String(i), name: say({ key: "machine." + place.kind }) + " · " + place.key, value: place.reserved?.[key] ?? null, before: place.estimate[key], color: key === "memory" ? taken : held,
      text: (place.reserved ? ui("machine.reserved") + " " + format(place.reserved[key]) + " · " : "") + ui("machine.estimate") + " " + format(place.estimate[key]),
      note: <>{[say(place.state), place.repository, ...place.groups.filter(group => group !== place.key)].filter(Boolean).join(" · ")}
        {key === "memory" && place.session && <> {who(place.session)}</>}</>,
    }))} />;
  return <DataPanel title={ui("machine.places")} note={places.length ? ui("machine.placesNote") : undefined}>
    {places.length ? <>
      <Text as="p" size="sm" weight="medium">{ui("machine.ram")}</Text>
      {bars("memory", size)}
      <Text as="p" size="sm" weight="medium">{ui("machine.cpu")}</Text>
      {bars("processors", exact)}
    </> : <Text size="sm" tone="subtle">{ui("machine.empty")}</Text>}
  </DataPanel>;
}

/// The programs Daoris started, on one clock that runs to the reading itself, never past it. Beside each bar stands how long it took and how it ended.
export function Programs({ programs, at }: { programs: readonly ProgramReading[]; at: string }) {
  const ended = ({ end, code }: ProgramReading) => [end ? say({ key: "machine." + end.toLowerCase() }) : ui("terminal.running"), code != null && ui("machine.code", { code: String(code) })];
  return <DataPanel title={ui("machine.programs")}>
    {programs.length ? <SpanTimeline label={ui("machine.programs")} now={at} height={260} spans={programs.map(program => ({
      key: program.started + "/" + program.pid, name: program.program + " · " + program.pid, start: program.started, end: program.ended, note: program.tree, tone: program.end ? "neutral" as const : "accent" as const,
      text: [formatDuration(ms(program.ended ?? at) - ms(program.started), lang), ...ended(program)].filter(Boolean).join(" · "),
    }))} /> : <Text size="sm" tone="subtle">{ui("machine.noPrograms")}</Text>}
  </DataPanel>;
}
