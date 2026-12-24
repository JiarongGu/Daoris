/* 来源自己起名的几种块。每种都是现成组件加上一点读法，加进映射就能用。 */
import { useState } from "react";
import { Countdown } from "../../calendar/index.ts";
import { MindMap, type MindTopic } from "../../canvas/index.ts";
import { Row, Stack, Text } from "../../foundation/index.ts";
import { Compare, Waveform, type Marker } from "../../media/index.ts";
import { Poll } from "../../workspace/index.ts";
import { displayRenderer as draw, type DisplayDrawing, type DisplayRenderer } from "../index.ts";
import { every, fields, number, text } from "./standard.tsx";

interface Pair { before: string; after: string; labels: [string, string] }

const compare = draw<Pair>({
  read: (data) => {
    const { before, after, labels } = fields(data);
    if (text(before) === undefined || text(after) === undefined) return undefined;
    const [first, second] = Array.isArray(labels) ? labels.map(String) : [];
    return { before: text(before)!, after: text(after)!, labels: [first ?? "之前", second ?? "之后"] };
  },
  Draw: ({ value }) => <Compare before={{ src: value.before, alt: value.labels[0], label: value.labels[0] }} after={{ src: value.after, alt: value.labels[1], label: value.labels[1] }} modes={["slide", "side"]} ratio={16 / 9} />,
});

interface Recording { peaks: number[]; seconds: number; markers: Marker[] }

function Sound({ value }: DisplayDrawing<Recording>) {
  const [time, setTime] = useState(0);
  const [picked, pick] = useState<Marker>();
  return (
    <Stack gap={2}>
      <Waveform label="口述录音" peaks={value.peaks} duration={value.seconds} time={time} onSeek={setTime} markers={value.markers} onMarkerPick={(marker) => { pick(marker); setTime(marker.time); }} height={64} />
      <Text size="sm" tone="subtle">{picked ? `停在“${picked.label}”` : "点波形或标记，跳到那里。"}</Text>
    </Stack>
  );
}

const recording = draw<Recording>({
  read: (data) => {
    const { peaks, seconds, markers } = fields(data);
    const marks = every(markers ?? [], (marker): Marker | undefined => number(marker.at) === undefined || text(marker.label) === undefined ? undefined : { id: text(marker.label)!, time: number(marker.at)!, label: text(marker.label)! });
    return Array.isArray(peaks) && number(seconds) !== undefined && marks ? { peaks: peaks.map(Number), seconds: number(seconds)!, markers: marks } : undefined;
  },
  Draw: Sound,
});

const countdown = draw<{ to: number; from: number; label: string }>({
  read: (data) => { const it = fields(data), to = Date.parse(String(it.to)), from = Date.parse(String(it.from)); return Number.isNaN(to) || Number.isNaN(from) ? undefined : { to, from, label: text(it.label) ?? "还有" }; },
  Draw: ({ value }) => <Row gap={2}><Text>{value.label}</Text><Countdown to={value.to} from={value.from} label={value.label} /></Row>,
});

/** 会画错的一种：高度是负数时，画到一半才发现。 */
function Stake({ value, inline }: DisplayDrawing<number>) {
  if (value < 0) throw new RangeError(`水尺没有 ${value} 米这一格`);
  if (inline) return <>{value} 米</>;
  return (
    <svg className="du-displays-demo-stake" viewBox="0 0 220 60" role="img" aria-label={`水尺 ${value} 米`}>
      {Array.from({ length: 11 }, (_, at) => <path key={at} d={`M${10 + at * 20} ${at % 5 ? 34 : 26}V44`} />)}
      <rect x="10" y="44" width={Math.min(200, value * 40)} height="8" rx="2" />
      <text x="10" y="16">{value} 米</text>
    </svg>
  );
}

const stake = draw<number>({ read: (data) => number(fields(data).metres), Draw: Stake });

function topic(node: Record<string, unknown>): MindTopic | undefined {
  const name = text(node.name);
  const inside = every(node.inside ?? [], topic);
  return name === undefined || !inside ? undefined : { id: name, text: name, note: text(node.note), children: inside };
}

/** 晚到的那一种。Workshop 用 React.lazy 过一会儿才把它交出来。 */
export const relations = {
  read: (data: unknown) => topic(fields(data)),
  Draw: ({ value }: DisplayDrawing<MindTopic>) => <div className="du-displays-demo-map"><MindMap root={value} direction="right" label="图版与材料的关系" /></div>,
};

export const custom: Record<string, DisplayRenderer<any>> = {
  "shore.compare": compare, "shore.recording": recording, "tide.countdown": countdown, "tide.stake": stake,
};

const people = [{ id: "lin", name: "林岸" }, { id: "wen", name: "闻潮" }];

/** 块里也能有要人动手的东西。做什么由宿主接着，来源给的数据里没有任何能执行的内容。 */
export const vote = (picked: string | undefined, onVote: (id: string) => Promise<void>): DisplayRenderer<any> => draw({
  read: (data) => { const it = fields(data), options = every(it.options, (option) => text(option.id) === undefined || text(option.text) === undefined ? undefined : { id: text(option.id)!, text: text(option.text)! }); return options && text(it.question) !== undefined ? { question: text(it.question)!, options } : undefined; },
  Draw: ({ value }) => <Poll question={value.question} value={picked ? [picked] : []} onVote={([id]) => id === undefined ? undefined : onVote(id)}
    options={value.options.map((option, at) => ({ ...option, voters: at === 0 ? people : picked === option.id ? [{ id: "me", name: "我" }] : [] }))} />,
});
