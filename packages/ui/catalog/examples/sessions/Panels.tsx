/* 面板里的东西：一条潮位曲线，一段输出，或者一份附件。缩小和放大画的是同一份数据。 */
import { useEffect, useRef } from "react";
import { TerminalView, type Attachment, type ConversationPanel, type ConversationPlace } from "../../../src/conversation/index.ts";
import { IconButton } from "../../../src/foundation/index.ts";
import { alive } from "./story.ts";
import type { Job } from "./data.ts";

const width = 288, height = 120, level = (hours: number) => 60 - 34 * Math.sin((hours - 1.2) * Math.PI / 6.2) - 10 * Math.sin(hours * Math.PI / 12.4);
const curve = (shift: number) => Array.from({ length: 73 }, (_, n) => `${n ? "L" : "M"}${n * width / 72} ${level(n / 3 - shift).toFixed(1)}`).join("");

/** 核对得越多，两条线靠得越近。 */
function Tide({ job, small }: { job: Job; small?: boolean }) {
  const { done = 0, total = 1 } = job.progress ?? {}, off = 2 * (1 - done / total);
  return <figure className="sessions-tide" data-small={small || undefined} aria-label={`推算和实测的潮位，核对了 ${done} 天，共 ${total} 天`}>
    <svg viewBox={`0 0 ${width} ${height}`} preserveAspectRatio="none" aria-hidden="true">
      {[30, 60, 90].map(y => <line key={y} x2={width} y1={y} y2={y} />)}
      <path className="sessions-tide-water" d={`${curve(0)}L${width} ${height}L0 ${height}Z`} /><path className="sessions-tide-real" d={curve(0)} /><path className="sessions-tide-told" d={curve(off)} />
    </svg>
    {!small && <><ol aria-hidden="true">{["0 时", "6 时", "12 时", "18 时", "24 时"].map(at => <li key={at}>{at}</li>)}</ol><figcaption><span data-real="">码头实测</span><span data-told="">推算</span><b>{done >= total ? "差 4 分钟以内" : `还差约 ${Math.max(1, Math.round(off * 60))} 分钟`}</b></figcaption></>}
  </figure>;
}

export const panelOf = (job: Job): ConversationPanel => ({
  id: job.id, title: job.title, icon: job.look === "tide" ? "chart" : "terminal", state: job.phase === "failed" ? "failed" : job.phase === "done" ? "done" : alive(job) ? "running" : "stopped", detail: job.progress ? `${job.progress.done}/${job.progress.total}` : job.log.at(-1),
  preview: job.look === "tide" ? <Tide job={job} small /> : <pre className="sessions-lines">{job.log.slice(-6).join("\n")}</pre>,
});

/** 放大的样子，占着详情的位置。缩小回到卡片下面，任务照常在跑。 */
export function BigPanel({ job, onMinimize, onClose }: { job: Job; onMinimize: () => void; onClose: () => void }) {
  const small = useRef<HTMLDivElement>(null);
  useEffect(() => { small.current?.querySelector("button")?.focus({ preventScroll: true }); }, [job.id]);
  return <section className="sessions-panel" aria-label={job.title}>
    <header><h3>{job.title}</h3>{job.progress && <small>{job.progress.done}/{job.progress.total}</small>}
      <div ref={small}><IconButton size="sm" icon="minus" label="缩小" onClick={onMinimize} /><IconButton size="sm" icon="close" label="关掉面板，任务不停" onClick={onClose} /></div></header>
    <div className="sessions-panel-room">{job.look === "tide" && <Tide job={job} />}<TerminalView text={job.log.join("\n")} live={alive(job)} most={job.look === "tide" ? 12 : 28} /></div>
  </section>;
}

/** 打开着的附件。`place` 是要看的那几个字，没有就从头看。 */
export interface Paper { file: Attachment; place?: ConversationPlace }

/** 附件的全文，也占着详情的位置。从查找过来时，停在找到的那几个字上。 */
export function PaperPanel({ paper: { file, place }, onClose }: { paper: Paper; onClose: () => void }) {
  const mark = useRef<HTMLElement>(null), { text = "" } = file, { before = "", text: wanted = "", after = "" } = place ?? {}, whole = wanted ? text.indexOf(before + wanted + after) : -1, at = whole < 0 ? whole : whole + before.length;
  useEffect(() => { mark.current?.scrollIntoView({ block: "center" }); }, [file, place]);
  return <section className="sessions-panel" aria-label={file.name}>
    <header><h3>{file.name}</h3><div><IconButton size="sm" icon="close" label="关掉附件" onClick={onClose} /></div></header>
    <div className="sessions-panel-room"><pre className="sessions-paper" tabIndex={0}>{at < 0 ? text : <>{text.slice(0, at)}<mark ref={mark}>{text.slice(at, at + wanted.length)}</mark>{text.slice(at + wanted.length)}</>}</pre></div>
  </section>;
}
