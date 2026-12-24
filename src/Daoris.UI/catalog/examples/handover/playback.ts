// 把一串 Act 变成可以前后走、可以从头重放的记录，并模拟一个会慢、也会失败的宿主。
import { useEffect, useReducer, useState } from "react";
import { useLatest } from "../../../src/foundation/index.ts";
import { hasGrace, start, step, upcoming, type Act, type Story } from "./story.ts";

/** states[n] 是前 n 个 Act 之后的样子。退回去再操作，后面的就从那里重新发生。 */
interface Tape { acts: Act[]; states: Story[]; at: number }
type Move = { go: number } | { act: Act } | { clear: true };
const blank: Tape = { acts: [], states: [start], at: 0 };

function turn(tape: Tape, move: Move): Tape {
  if ("clear" in move) return blank;
  if ("go" in move) return { ...tape, at: Math.max(0, Math.min(move.go, tape.acts.length)) };
  const now = tape.states[tape.at]!, next = step(now, move.act);
  return next === now ? tape : { acts: [...tape.acts.slice(0, tape.at), move.act], states: [...tape.states.slice(0, tape.at + 1), next], at: tape.at + 1 };
}

export function usePlayback() {
  const [tape, move] = useReducer(turn, blank);
  const [playing, setPlaying] = useState(false), [sending, setSending] = useState(false), [failing, setFailing] = useState(false);
  const { acts, states, at } = tape, story = states[at]!, recorded = at < acts.length, beat = recorded ? undefined : upcoming(story), canGo = recorded || !!beat;

  const forward = useLatest(() => (recorded ? move({ go: at + 1 }) : beat && move({ act: { type: "beat", beat } })));
  // 你的操作在路上时先不往前走，免得它送到时事情已经过去。
  useEffect(() => {
    if (!playing || sending || !canGo) return;
    const timer = window.setTimeout(forward, beat && hasGrace(beat) ? 6000 : 1600);
    return () => window.clearTimeout(timer);
  }, [playing, sending, canGo, beat, at, forward]);

  const deliver = useLatest((act: Act) => {
    setSending(false);
    if (failing) { setFailing(false); throw new Error("（模拟）没有送到。写好的内容还在，可以再试"); }
    if (step(story, act) === story) throw new Error("这一步已经过去，现在改不了");
    move({ act });
  });
  /** 所有组件回调的唯一出口。换成真实宿主时，只改这里。 */
  const host = (act: Act): Promise<void> => {
    setSending(true);
    return new Promise<void>((resolve) => { window.setTimeout(resolve, 400); }).then(() => deliver(act));
  };

  return {
    story, acts, states, at, playing, canGo, failing, host, setPlaying, setFailing,
    back: () => { setPlaying(false); move({ go: at - 1 }); },
    forward: () => { setPlaying(false); forward(); },
    replay: () => { move({ go: 0 }); setPlaying(true); },
    clear: () => { setPlaying(false); move({ clear: true }); },
  };
}
