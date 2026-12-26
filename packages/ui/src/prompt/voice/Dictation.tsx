/* 听写。说的话先在这里成形，采用以后才进草稿，放弃就当没说过。 */
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useRef, type KeyboardEvent, type PointerEvent } from "react";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { Hint } from "../../foundation/Hint.tsx";
import { useLatest, useNow, useMergedRef } from "../../foundation/hooks.ts";
import { Icon } from "../../foundation/Icon.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { clockText } from "../core/format.ts";
import type { LevelSource, VoiceState } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { joinSpeech, voiceSpent } from "./state.ts";
import { RecordingWaveform } from "./RecordingWaveform.tsx";
import "../styles/chip.css";
import "../styles/send.css";
import "../styles/voice.css";

export interface DictateButtonProps extends RootProps<HTMLElement> {
  onStart: () => void;
  /** 给了它就能按住说话：按下开始，松开调用它。短按仍是点一下开始。 */
  onRelease?: () => void;
  unavailable?: string | undefined;
  active?: boolean;
  shortcut?: string;
  size?: "sm" | "md";
}

export function DictateButton({ onStart, onRelease, unavailable, active, shortcut, size = "md", className, style, ref }: DictateButtonProps) {
  const words = usePromptWords();
  const start = useLatest(onStart), release = useLatest(onRelease);
  /** 这一次是按住，松开以后跟着来的点击不算。 */
  const held = useRef(false);
  const waiting = useRef<ReturnType<typeof setTimeout>>(undefined);
  useEffect(() => () => clearTimeout(waiting.current), []);
  const down = (event: PointerEvent<HTMLButtonElement>) => {
    held.current = false;
    if (!onRelease || unavailable || active || event.button !== 0) return;
    waiting.current = setTimeout(() => { held.current = true; start(); }, 260);
    // 开始以后这枚按钮多半会被听写面板换掉，松开要在窗口上等。
    const done = () => {
      window.removeEventListener("pointerup", done);
      window.removeEventListener("pointercancel", done);
      clearTimeout(waiting.current);
      if (held.current) release();
    };
    window.addEventListener("pointerup", done);
    window.addEventListener("pointercancel", done);
  };
  return (
    <Hint className={className} style={style} ref={ref} content={unavailable ?? (onRelease ? `${words.voice.dictate}，${words.voice.hold}` : words.voice.dictate)} shortcut={unavailable ? undefined : shortcut}>
      <button type="button" className="du-prompt-chip du-prompt-chip-bare" data-size={size} aria-label={words.voice.dictate} aria-pressed={active} aria-disabled={unavailable ? true : undefined}
        onPointerDown={down} onContextMenu={event => { if (held.current) event.preventDefault(); }}
        onClick={() => { if (!unavailable && !held.current) onStart(); held.current = false; }}>
        <Icon name="microphone" size="md" />
      </button>
    </Hint>
  );
}

export interface DictationPanelProps extends RootProps {
  state: VoiceState;
  levels?: LevelSource;
  /** 采用：把已定的字交出来。还在听时如果给了 onFinish，会改为调用它。 */
  onAccept: (text: string) => void;
  onDiscard: () => void;
  onPause?: () => void;
  onResume?: () => void;
  /** 还在听时按了采用。应用停止收音，等最后几个字定下来，再自己放进草稿。 */
  onFinish?: () => void;
  onRetry?: () => void;
  /** 打开后焦点放到“采用”上，回车采用，Esc 放弃。默认是。 */
  autoFocus?: boolean;
}

/** 听写时占住输入框里文字的位置。 */
export function DictationPanel({ state, levels, onAccept, onDiscard, onPause, onResume, onFinish, onRetry, autoFocus = true, className, style, ref }: DictationPanelProps) {
  const words = usePromptWords();
  const { phase, text, partial, error, problemText } = state;
  const live = phase === "listening";
  const now = useNow(state.since === undefined ? 0 : 250);
  const root = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(root, ref);
  const script = useRef<HTMLDivElement>(null);
  const waiting = phase === "asking" || phase === "connecting" || phase === "finishing" || phase === "reconnecting";
  const all = joinSpeech(text, partial);
  useEffect(() => { if (autoFocus) root.current?.focus({ preventScroll: true }); }, [autoFocus]);
  // 字多了总看得到最新的一行。
  useEffect(() => { const node = script.current; if (node) node.scrollTop = node.scrollHeight; }, [all]);
  const accept = useLatest(() => {
    if (phase === "finishing" || phase === "asking" || phase === "connecting") return;
    if (live && onFinish) onFinish();
    else if (all.trim()) onAccept(all.trim());
    else onDiscard();
  });
  const keys = (event: KeyboardEvent) => {
    if (event.key === "Escape") { event.preventDefault(); event.stopPropagation(); onDiscard(); }
    else if (event.key === "Enter" && event.target === root.current) { event.preventDefault(); accept(); }
    else if (event.key === " " && event.target === root.current) { event.preventDefault(); if (live) onPause?.(); else if (phase === "paused") onResume?.(); }
  };
  return (
    <div style={style} ref={outer} role="group" tabIndex={-1} aria-label={words.voice.dictate} className={cx("du-prompt-dictation", className)} data-phase={phase} onKeyDown={keys}>
      <div ref={script} className="du-prompt-dictation-text" aria-live="polite">
        {all ? <><span>{text}</span>{partial && <span data-partial="">{joinSpeech(text, partial).slice(text.length)}</span>}</> : phase === "failed" ? null : <span data-partial="">{live ? words.voice.listening : words.voice.phases[phase]}</span>}
        {phase === "failed" && <p role="alert"><Icon name="alert" size="md" />{problemText ?? words.voice.problems[error ?? "other"]}</p>}
      </div>
      <div className="du-prompt-dictation-bar">
        <IconButton size="sm" icon="close" label={words.voice.discard} shortcut="esc" onClick={onDiscard} />
        {phase !== "failed" && <RecordingWaveform levels={levels} live={live && !state.muted} />}
        {phase === "failed" ? <span className="du-prompt-dictation-gap" /> : <time role="timer">{waiting ? <Spinner size="sm" label={words.voice.phases[phase]} /> : clockText(voiceSpent(state, now), words)}</time>}
        {live && onPause && <IconButton size="sm" icon="pause" label={words.voice.pause} shortcut="space" onClick={onPause} />}
        {phase === "paused" && onResume && <IconButton size="sm" icon="microphone" label={words.voice.resume} shortcut="space" onClick={onResume} />}
        {phase === "failed" && onRetry && <Button size="sm" onClick={onRetry}>{words.voice.retry}</Button>}
        {(phase !== "failed" || all) && <button type="button" className="du-prompt-send" data-size="sm" aria-label={words.voice.accept} title={words.voice.accept} aria-disabled={waiting || undefined} onClick={() => accept()}><Icon name="check" size="md" /></button>}
      </div>
    </div>
  );
}
