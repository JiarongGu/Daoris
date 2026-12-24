/* 一个假的对方：用定时器走完送达、做事、回话。只在这个页面里，不连接任何东西。 */
import { useCallback, useEffect, useRef, useState } from "react";
import { draftOf } from "../core/draft.ts";
import type { ComposerActivity, Delivery, DeliveryStage, PromptDraft, PromptSubmission, QueuedPrompt } from "../types.ts";
import { people } from "./data.ts";

export interface Said { id: string; mine: boolean; draft: PromptDraft; extra?: string; deliveries?: Delivery[] }

let count = 0;
const next = (kind: string) => `${kind}${++count}`;

export function useLocalAgent() {
  const [said, setSaid] = useState<Said[]>([{ id: "m0", mine: false, draft: draftOf("报名表的备注丢失，是因为连接在写入之前就关闭了。我可以先修好它，再补一个测试。") }]);
  const [activity, setActivity] = useState<ComposerActivity>("idle");
  const [queue, setQueue] = useState<QueuedPrompt[]>([]);
  const [paused, setPaused] = useState(false);
  const timers = useRef(new Set<ReturnType<typeof setTimeout>>());
  const work = useRef<ReturnType<typeof setTimeout>>(undefined);
  const later = useCallback((ms: number, act: () => void) => {
    const timer = setTimeout(() => { timers.current.delete(timer); act(); }, ms);
    timers.current.add(timer);
    return timer;
  }, []);
  useEffect(() => { const all = timers.current; return () => { all.forEach(clearTimeout); all.clear(); }; }, []);

  const mark = useCallback((message: string, stage: DeliveryStage, reply?: string) => setSaid(all => all.map(item => item.id === message ? { ...item, deliveries: item.deliveries?.map(one => ({ ...one, stage, at: { ...one.at, [stage]: Date.now() }, ...(reply ? { reply } : {}) })) } : item)), []);

  const begin = useCallback((draft: PromptDraft, extra?: string, slow = false) => {
    const id = next("m");
    setSaid(all => [...all, { id, mine: true, draft, ...(extra ? { extra } : {}), deliveries: [{ id: next("d"), to: people[0]!, stage: "sent", at: { sent: Date.now() } }] }]);
    later(500, () => mark(id, "delivered"));
    later(slow ? 2600 : 1200, () => mark(id, "read"));
    later(slow ? 3400 : 2000, () => mark(id, "accepted", "收到，这就看。"));
  }, [later, mark]);

  const run = useCallback((draft: PromptDraft, extra?: string) => {
    setPaused(false);
    begin(draft, extra);
    setActivity("running");
    clearTimeout(work.current);
    work.current = later(9000, () => { setSaid(all => [...all, { id: next("m"), mine: false, draft: draftOf("做好了。（这是本地示例的固定回复）") }]); setActivity("idle"); });
  }, [begin, later]);

  // 空下来就接着送下一条。
  useEffect(() => {
    if (activity !== "idle" || paused) return;
    const first = queue.find(item => item.state === "waiting" && item.due === undefined);
    if (!first) return;
    const timer = setTimeout(() => { setQueue(all => all.filter(item => item.id !== first.id)); run(draftOf(first.text)); }, 900);
    return () => clearTimeout(timer);
  }, [activity, paused, queue, run]);

  const stop = useCallback(() => {
    clearTimeout(work.current);
    setActivity("stopping");
    // 停下以后队列也先停着，要不要接着送由人决定。
    setPaused(true);
    later(900, () => { setActivity("idle"); setSaid(all => [...all, { id: next("m"), mine: false, draft: draftOf("已停在这里。做好的部分都留着。") }]); });
  }, [later]);

  const submit = useCallback((submission: PromptSubmission) => {
    const extra = [submission.attachments.length ? `${submission.attachments.length} 个附件` : "", submission.quotes.length ? `${submission.quotes.length} 段引用` : "", submission.mode === "shell" ? "直接运行" : submission.mode === "note" ? "记入项目" : ""].filter(Boolean).join(" · ");
    if (submission.how === "queue" || submission.at !== undefined) {
      setQueue(all => [...all, { id: next("q"), text: submission.text, state: "waiting", ...(submission.attachments.length ? { attachments: submission.attachments.length } : {}), ...(submission.at === undefined ? {} : { due: submission.at }) }]);
      return;
    }
    if (submission.how === "steer") { begin(submission.draft, [extra, "中途告诉"].filter(Boolean).join(" · "), true); return; }
    run(submission.draft, extra);
  }, [begin, run]);

  return { said, setSaid, activity, setActivity, queue, setQueue, paused, setPaused, submit, stop, run };
}
