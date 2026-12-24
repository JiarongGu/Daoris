/*
  语音的状态只由事件推进。麦克风、识别、通话都在应用那边，这里收到什么就显示什么。
  reduceVoice 是纯函数，应用可以放进自己的存储，也可以直接用 useVoice。
*/
import { useCallback, useReducer } from "react";
import type { LevelSource, VoiceEvent, VoiceState } from "../types.ts";

export const quietVoice: VoiceState = { phase: "off", text: "", partial: "", muted: false, captions: [], spent: 0 };

const CAPTIONS = 60;

/** 两段识别结果接在一起：西文之间补空格，汉字之间不补。 */
export function joinSpeech(before: string, next: string): string {
  const piece = next.trim();
  if (!before || !piece) return before + piece;
  return /[A-Za-z0-9,.!?;:]$/.test(before) && /^[A-Za-z0-9]/.test(piece) ? `${before} ${piece}` : before + piece;
}

export function voiceSpent(state: VoiceState, now: number): number {
  return state.spent + (state.since === undefined ? 0 : Math.max(0, now - state.since));
}

function halt(state: VoiceState, at: number | undefined): VoiceState {
  const { since, ...rest } = state;
  return { ...rest, spent: at === undefined || since === undefined ? state.spent : state.spent + Math.max(0, at - since) };
}

export function reduceVoice(state: VoiceState, event: VoiceEvent): VoiceState {
  // 已经结束或失败以后，迟到的识别结果仍收下，别的不再理会。
  const over = state.phase === "ended" || state.phase === "failed";
  switch (event.type) {
    case "reset": return quietVoice;
    case "ask": return { ...quietVoice, phase: "asking" };
    case "connect": return over || state.phase === "off" ? { ...quietVoice, phase: "connecting" } : { ...state, phase: "connecting" };
    case "listen": {
      const { problem: _, problemText: __, ...rest } = state;
      return { ...rest, phase: "listening", since: state.since ?? event.at };
    }
    case "partial": return over ? state : { ...state, partial: event.text };
    case "final": return { ...state, text: joinSpeech(state.text, event.text), partial: "" };
    case "pause": return over ? state : { ...halt(state, event.at), phase: "paused" };
    case "finish": return over ? state : { ...halt(state, event.at), phase: "finishing" };
    case "think": return over ? state : { ...state, phase: "thinking" };
    case "speak": return over ? state : { ...state, phase: "speaking" };
    case "caption": {
      const at = state.captions.findIndex(item => item.id === event.caption.id);
      return { ...state, captions: at < 0 ? [...state.captions, event.caption].slice(-CAPTIONS) : state.captions.with(at, event.caption) };
    }
    case "mute": return { ...state, muted: event.muted };
    case "reconnect": return over ? state : { ...state, phase: "reconnecting" };
    case "end": return over ? state : { ...halt(state, event.at), phase: "ended" };
    case "fail": return {
      ...halt(state, event.at), phase: "failed", problem: event.problem,
      // 还没定下来的字也留住，不让人白说。
      text: joinSpeech(state.text, state.partial), partial: "", ...(event.text === undefined ? {} : { problemText: event.text }),
    };
  }
}

export const useVoice = (initial: VoiceState = quietVoice): [VoiceState, (event: VoiceEvent) => void] => {
  const [state, send] = useReducer(reduceVoice, initial);
  return [state, useCallback((event: VoiceEvent) => send(event), [])];
};

export interface LevelFeed extends LevelSource { push: (level: number) => void }

/** 应用把量到的音量推进来，波形和光球自己取。 */
export function createLevelFeed(): LevelFeed {
  const listeners = new Set<(level: number) => void>();
  return {
    push(level) { const safe = Number.isFinite(level) ? Math.min(1, Math.max(0, level)) : 0; listeners.forEach(listener => listener(safe)); },
    subscribe(listener) { listeners.add(listener); return () => { listeners.delete(listener); }; },
  };
}
