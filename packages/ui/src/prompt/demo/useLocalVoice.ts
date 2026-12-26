/* 假的听写与通话：定时送出文字和音量。不使用麦克风，也不播放声音。 */
import { useCallback, useEffect, useMemo, useRef } from "react";
import type { VoiceProblem } from "../types.ts";
import { createLevelFeed, useVoice } from "../voice/state.ts";

const speech = [["把报名表", "把报名表的备注"], ["改成必填，", "改成必填"], ["另外在提交之后", "另外在提交之后显示"], ["一句感谢的话。"]];
const finals = ["把报名表的备注", "改成必填，", "另外在提交之后显示", "一句感谢的话。"];

export function useLocalVoice() {
  const [state, send] = useVoice();
  const levels = useMemo(createLevelFeed, []);
  const timers = useRef<ReturnType<typeof setTimeout>[]>([]);
  const clear = useCallback(() => { timers.current.forEach(clearTimeout); timers.current = []; }, []);
  const later = useCallback((ms: number, act: () => void) => { timers.current.push(setTimeout(act, ms)); }, []);
  useEffect(() => clear, [clear]);

  const loud = (state.phase === "listening" && !state.muted) || state.phase === "speaking";
  useEffect(() => {
    if (!loud) return;
    let step = 0;
    const timer = setInterval(() => { step += 1; levels.push(Math.max(0, Math.sin(step / 4) * 0.35 + Math.sin(step / 1.7) * 0.25 + 0.3 * Math.random() + 0.08)); }, 50);
    return () => clearInterval(timer);
  }, [loud, levels]);

  const talk = useCallback((from = 0) => {
    speech.slice(from).forEach((partials, i) => {
      partials.forEach((text, j) => later(500 + i * 1500 + j * 450, () => send({ type: "partial", text })));
      later(500 + i * 1500 + 1100, () => send({ type: "final", text: finals[from + i]! }));
    });
  }, [later, send]);

  const dictate = useCallback(() => {
    clear();
    send({ type: "ask" });
    later(500, () => { send({ type: "listen", at: Date.now() }); talk(); });
  }, [clear, later, send, talk]);

  const call = useCallback(() => {
    clear();
    send({ type: "reset" });
    send({ type: "connect" });
    later(1100, () => send({ type: "listen", at: Date.now() }));
    later(1700, () => send({ type: "caption", caption: { id: "1", who: "person", text: "活动那天要是下雨", done: false } }));
    later(2800, () => { send({ type: "caption", caption: { id: "1", who: "person", text: "活动那天要是下雨，怎么安排比较好？", done: true } }); send({ type: "think" }); });
    later(4200, () => { send({ type: "speak" }); send({ type: "caption", caption: { id: "2", who: "agent", text: "可以先把室内的场地留着，", done: false } }); });
    later(6200, () => send({ type: "caption", caption: { id: "2", who: "agent", text: "可以先把室内的场地留着，前一天中午看预报再决定。", done: true } }));
    later(8200, () => send({ type: "listen", at: Date.now() }));
  }, [clear, later, send]);

  const fail = useCallback((problem: VoiceProblem) => { clear(); send({ type: "fail", error: problem, at: Date.now() }); }, [clear, send]);
  const pause = useCallback(() => { clear(); send({ type: "pause", at: Date.now() }); }, [clear, send]);
  const resume = useCallback(() => { send({ type: "listen", at: Date.now() }); talk(2); }, [send, talk]);
  const reset = useCallback(() => { clear(); send({ type: "reset" }); }, [clear, send]);
  const hangUp = useCallback(() => { clear(); send({ type: "end", at: Date.now() }); }, [clear, send]);
  return { state, send, levels, dictate, call, fail, pause, resume, reset, hangUp };
}
