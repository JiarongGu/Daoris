/* 语音通话。bar 接在输入栏上，stage 占一整块。画面只反映应用报来的状态。 */
import { useEffect, useRef, useState, type CSSProperties } from "react";
import { Button } from "../../foundation/Button.tsx";
import { useNow, useMergedRef } from "../../foundation/hooks.ts";
import { Icon } from "../../foundation/Icon.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { clockText } from "../core/format.ts";
import { OptionPicker } from "../pickers/PlacePicker.tsx";
import type { LevelSource, VoiceDevice, VoiceState } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { voiceSpent } from "./state.ts";
import { RecordingWaveform } from "./RecordingWaveform.tsx";
import "../styles/voice.css";

export interface VoiceCallProps extends RootProps<HTMLElement> {
  state: VoiceState;
  /** 正在说话那一方的音量。 */
  levels?: LevelSource;
  variant?: "bar" | "stage";
  /** 对方的名字。 */
  name?: string;
  onHangUp: () => void;
  onMutedChange?: (muted: boolean) => void;
  onRestart?: () => void;
  /** 回到打字，通话可以继续也可以结束，由应用定。 */
  onType?: () => void;
  onClose?: () => void;
  devices?: readonly VoiceDevice[];
  device?: string | null;
  onDevice?: (id: string) => void;
  voices?: readonly VoiceDevice[];
  voice?: string | null;
  onVoice?: (id: string) => void;
  captions?: boolean;
  onCaptionsChange?: (on: boolean) => void;
}

/** 光球：随音量起伏，颜色跟着谁在说话。 */
export function VoiceOrb({ state, levels, size = 148, className, style, ref }: { state: VoiceState; levels?: LevelSource | undefined; size?: number } & RootProps) {
  const node = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(node, ref);
  useEffect(() => {
    let shown = 0, target = 0, frame = 0;
    const move = () => {
      // 起得快，落得慢，看起来才像在呼吸。
      shown += (target - shown) * (target > shown ? 0.42 : 0.12);
      node.current?.style.setProperty("--_level", shown.toFixed(3));
      target *= 0.92;
      frame = shown > 0.004 || target > 0.004 ? requestAnimationFrame(move) : 0;
    };
    const off = levels?.subscribe(level => { target = Math.max(target, level); if (!frame) frame = requestAnimationFrame(move); });
    return () => { off?.(); cancelAnimationFrame(frame); };
  }, [levels]);
  return <div ref={outer} className={cx("du-prompt-orb", className)} data-phase={state.phase} data-muted={state.muted || undefined} aria-hidden="true" style={{ "--_size": `${size}px`, ...style } as CSSProperties}><i /><i /><i /></div>;
}

function Captions({ state, name }: { state: VoiceState; name: string }) {
  const words = usePromptWords();
  const box = useRef<HTMLDivElement>(null);
  const pinned = useRef(true);
  useEffect(() => { const node = box.current; if (node && pinned.current) node.scrollTop = node.scrollHeight; }, [state.captions]);
  return (
    <div ref={box} className="du-prompt-captions" role="log" aria-label={words.voice.captions} tabIndex={0} onScroll={event => { const node = event.currentTarget; pinned.current = node.scrollHeight - node.scrollTop - node.clientHeight < 24; }}>
      {state.captions.map(line => <p key={line.id} data-who={line.who} data-open={!line.done || undefined}><b>{line.who === "person" ? words.voice.you : name}</b>{line.text}</p>)}
    </div>
  );
}

export function VoiceCall(props: VoiceCallProps) {
  const { state, levels, variant = "stage", name = "", onHangUp, onMutedChange, onRestart, onType, onClose, devices, device = null, onDevice, voices, voice = null, onVoice, captions, onCaptionsChange } = props;
  const words = usePromptWords();
  const [own, setOwn] = useState(true);
  const showing = captions ?? own;
  const now = useNow(state.since === undefined ? 0 : 500);
  const { phase, muted } = state;
  const over = phase === "ended" || phase === "failed";
  const time = clockText(voiceSpent(state, now), words);
  const status = phase === "failed" ? state.problemText ?? words.voice.problems[state.error ?? "other"] : phase === "listening" && muted ? words.voice.muted : words.voice.phases[phase];
  const last = state.captions.at(-1);
  const acts = over ? (
    <>{onRestart && <Button variant="solid" size={variant === "bar" ? "sm" : "md"} onClick={onRestart}>{phase === "failed" ? words.voice.retry : words.voice.again}</Button>}
      {onClose && <Button size={variant === "bar" ? "sm" : "md"} onClick={onClose}>{words.close}</Button>}</>
  ) : (
    <>
      {onMutedChange && <button type="button" className="du-prompt-call-act" aria-pressed={muted} aria-label={muted ? words.voice.unmute : words.voice.mute} title={muted ? words.voice.unmute : words.voice.mute} onClick={() => onMutedChange(!muted)}><span data-off={muted || undefined}><Icon name="microphone" size={variant === "bar" ? "md" : "lg"} /></span></button>}
      {variant === "stage" && <button type="button" className="du-prompt-call-act" aria-pressed={showing} aria-label={words.voice.captions} title={words.voice.captions} onClick={() => { setOwn(!showing); onCaptionsChange?.(!showing); }}><Icon name="text" size="lg" /></button>}
      {onType && <button type="button" className="du-prompt-call-act" aria-label={words.voice.type} title={words.voice.type} onClick={onType}><Icon name="keyboard" size={variant === "bar" ? "md" : "lg"} /></button>}
      <button type="button" className="du-prompt-call-act du-prompt-call-end" aria-label={words.voice.hangUp} title={words.voice.hangUp} onClick={onHangUp}><Icon name="close" size={variant === "bar" ? "md" : "lg"} /></button>
    </>
  );
  if (variant === "bar") return (
    <section style={props.style} ref={props.ref} className={cx("du-prompt-call-bar", props.className)} aria-label={words.voice.call} data-phase={phase}>
      <VoiceOrb state={state} levels={levels} size={30} />
      <div className="du-prompt-call-said"><span role="status">{status}</span>{last && !over ? <small>{last.text}</small> : over ? <small>{words.voice.lasted(time)}</small> : null}</div>
      {!over && <><RecordingWaveform levels={levels} live={(phase === "listening" && !muted) || phase === "speaking"} /><time role="timer">{time}</time></>}
      <div className="du-prompt-call-acts">{acts}</div>
    </section>
  );
  return (
    <section style={props.style} ref={props.ref} className={cx("du-prompt-call", props.className)} aria-label={words.voice.call} data-phase={phase}>
      <header>
        <span>{name}</span><time role="timer">{over ? words.voice.lasted(time) : time}</time>
        <div>
          {!over && voices && onVoice && <OptionPicker label={words.voice.voice} icon="speaker" options={voices} value={voice} onChange={onVoice} width={240} />}
          {!over && devices && onDevice && <OptionPicker label={words.voice.device} icon="microphone" options={devices} value={device} onChange={onDevice} width={260} />}
        </div>
      </header>
      <div className="du-prompt-call-middle"><VoiceOrb state={state} levels={levels} /><p role="status" className={cx("du-prompt-call-status", phase === "failed" && "du-prompt-call-trouble")}>{status}</p></div>
      {showing && state.captions.length > 0 && <Captions state={state} name={name} />}
      <footer>{acts}</footer>
    </section>
  );
}
