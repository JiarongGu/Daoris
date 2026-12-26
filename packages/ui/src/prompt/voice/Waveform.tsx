import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useRef } from "react";
import { useReducedMotion } from "../../foundation/hooks.ts";
import type { LevelSource } from "../types.ts";
import "../styles/voice.css";

export interface RecordingWaveformProps extends Pick<RootProps, "className" | "style"> {
  levels: LevelSource | undefined;
  /** 停住时波形不再前进，已有的留着。 */
  live: boolean;
  label?: string;
}

const STEP = 5, BAR = 2.5, EVERY = 58;

/** 往左走的音量条。直接画在画布上，不经过 React。减少动态效果时只画当前音量。 */
export function RecordingWaveform({ levels, live, label, className, style }: RecordingWaveformProps) {
  const canvas = useRef<HTMLCanvasElement>(null);
  const still = useReducedMotion();
  const past = useRef<number[]>([]);
  useEffect(() => {
    const node = canvas.current;
    const pen = node?.getContext("2d");
    if (!node || !pen) return;
    let peak = 0, last = performance.now(), frame = 0;
    const off = levels?.subscribe(level => { peak = Math.max(peak, level); });
    const draw = () => {
      const { clientWidth: width, clientHeight: height } = node;
      const scale = window.devicePixelRatio || 1;
      if (node.width !== Math.round(width * scale) || node.height !== Math.round(height * scale)) { node.width = Math.round(width * scale); node.height = Math.round(height * scale); }
      pen.setTransform(scale, 0, 0, scale, 0, 0);
      pen.clearRect(0, 0, width, height);
      pen.fillStyle = getComputedStyle(node).color;
      const count = Math.ceil(width / STEP);
      for (let i = 0; i < count; i += 1) {
        const level = still ? past.current.at(-1) ?? 0 : past.current[past.current.length - 1 - i] ?? 0;
        const tall = Math.max(2.5, level * (height - 4));
        pen.globalAlpha = level ? 1 : 0.35;
        pen.beginPath();
        pen.roundRect(width - (i + 1) * STEP, (height - tall) / 2, BAR, tall, BAR / 2);
        pen.fill();
      }
    };
    const tick = (now: number) => {
      if (now - last >= (still ? 250 : EVERY)) {
        last = now;
        past.current.push(Math.sqrt(peak));
        if (past.current.length > 600) past.current.splice(0, 200);
        peak = 0;
        draw();
      }
      frame = requestAnimationFrame(tick);
    };
    draw();
    if (live) frame = requestAnimationFrame(tick);
    const sizes = new ResizeObserver(draw);
    sizes.observe(node);
    return () => { cancelAnimationFrame(frame); off?.(); sizes.disconnect(); };
  }, [levels, live, still]);
  return <canvas style={style} ref={canvas} className={cx("du-prompt-wave", className)} {...(label ? { role: "img", "aria-label": label } : { "aria-hidden": true })} />;
}
