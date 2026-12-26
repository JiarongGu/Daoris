import type { RootProps } from "../foundation/utils.ts";
import { useId, useState, type KeyboardEvent, type ReactNode } from "react";
import { Icon } from "./core/icons.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import { Range, Waiting } from "./controls.tsx";
import { flipCrop, isWhole, renderCrop, turnCrop, type CropOutput, type CropValue } from "./core/crop.ts";
import { clamp, coverScale, fitZoom, largestCrop, moveCrop, reshapeCrop, resizeCrop, turned, type CropHandle } from "./core/geometry.ts";
import { cx, isComposing, useControlled, useDrag, useSize } from "./core/hooks.ts";
import type { Rect, Size } from "./core/types.ts";
import { useMediaWords } from "./core/words.tsx";
import "./styles/base.css";
import { Segments, type SegmentOption } from "../foundation/segments.tsx";
import { Empty } from "../foundation/empty.tsx";
import "./styles/crop.css";

export interface CropRatio {
  id: string;
  label: string;
  /** 宽除以高；不给是自由比例，"original" 跟随原图。 */
  value?: number | "original";
}

export interface CropperProps extends RootProps {
  src: string;
  alt: string;
  /** 可选的比例；只给一项就锁死，不显示选择。 */
  ratios?: readonly CropRatio[];
  /** 开始时用哪个比例的 id。默认第一项。 */
  defaultRatio?: string;
  /** 裁剪结果；给了就由外面管。 */
  value?: CropValue;
  defaultValue?: CropValue;
  onChange?: (value: CropValue) => void;
  /** 用圆形遮罩，适合头像。请同时只给 1:1 一种比例。 */
  round?: boolean;
  /** 开始和复原时框住整张图。不给就留一圈边，看得出能拖。 */
  whole?: boolean;
  /** 裁出来最小多少像素。默认 16。 */
  smallest?: number;
  output?: CropOutput;
  /** 按下完成时，画好的图交到这里。返回的 Promise 没结束前按钮一直忙。 */
  onApply?: (image: Blob, value: CropValue) => void | Promise<void>;
  /** 整张图原样没动就按了完成。给了就调用它，不再重新生成一遍，免得白白压缩一次。 */
  onKeep?: () => void;
  onCancel?: () => void;
  /** 显示旋转、翻转和校正。默认显示。 */
  adjust?: boolean;
  /** 放在底部左边的内容。 */
  end?: ReactNode;
}

const handles: CropHandle[] = ["nw", "n", "ne", "e", "se", "s", "sw", "w"];
const arrows: Record<string, [number, number] | undefined> = {
  ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1],
};
const edge = 20;

/** 裁剪：拖框、拖角、定比例、转向、校正倾斜，或直接写宽高。 */
export function Cropper({
  src, alt, ratios, defaultRatio, value, defaultValue, onChange, round, whole, smallest = 16, output, onApply, onKeep, onCancel,
  adjust = true, end, className, style, ref,
}: CropperProps) {
  const words = useMediaWords();
  const hint = useId();
  const stage = useSize<HTMLDivElement>();
  const choices: readonly CropRatio[] = ratios?.length ? ratios : [
    { id: "free", label: words.ratioFree }, { id: "original", label: words.ratioOriginal, value: "original" },
    { id: "1:1", label: "1:1", value: 1 }, { id: "4:3", label: "4:3", value: 4 / 3 },
    { id: "3:2", label: "3:2", value: 3 / 2 }, { id: "16:9", label: "16:9", value: 16 / 9 }, { id: "9:16", label: "9:16", value: 9 / 16 },
  ];
  const [picked, setPicked] = useState(defaultRatio ?? choices[0].id);
  const [loaded, setLoaded] = useState<{ src: string; size?: Size }>();
  const [attempt, setAttempt] = useState(0);
  const [work, setWork] = useState<"idle" | "busy" | "failed">("idle");
  const [kept, setKept] = useControlled<CropValue | undefined>(value, defaultValue, (next) => next && onChange?.(next));

  const natural = loaded?.src === src ? loaded.size : undefined;
  const failed = loaded?.src === src && !loaded.size;
  const choice = choices.find((item) => item.id === picked) ?? choices[0];
  const ratioFor = (item: CropRatio, size: Size) => (item.value === "original" ? size.width / size.height : item.value);

  const fresh = (size: Size, by = choice): CropValue => ({
    ...largestCrop(size, ratioFor(by, size), whole || by.value === "original" ? 1 : 0.86), turns: 0, flipX: false, flipY: false, tilt: 0,
  });
  const crop = natural ? kept ?? fresh(natural) : undefined;
  const canvas = natural && crop ? turned(natural, crop.turns) : { width: 0, height: 0 };
  const ratio = natural ? ratioFor(choice, canvas) : undefined;
  const scale = fitZoom(canvas, { width: stage.size.width - edge * 2, height: stage.size.height - edge * 2 }, true);

  const commit = (next: CropValue) => {
    setWork((old) => (old === "failed" ? "idle" : old));
    setKept(next);
  };
  const reframe = (rect: Rect) => crop && commit({ ...crop, ...rect });

  const drag = useDrag<{ rect: Rect; handle: CropHandle | null }>({
    start: (event) => crop && work !== "busy"
      ? { rect: crop, handle: (event.currentTarget.dataset.handle as CropHandle | undefined) ?? null }
      : null,
    move: ({ rect, handle }, dx, dy) => {
      const [x, y] = [dx / scale, dy / scale];
      reframe(handle ? resizeCrop(rect, handle, x, y, canvas, ratio, smallest) : moveCrop(rect, x, y, canvas));
    },
    slop: 1,
  });

  const keys = (event: KeyboardEvent, handle: CropHandle | null) => {
    const arrow = arrows[event.key];
    if (!arrow || !crop || work === "busy") return;
    event.preventDefault();
    event.stopPropagation();
    const by = event.shiftKey ? 10 : 1;
    const [dx, dy] = [arrow[0] * by, arrow[1] * by];
    reframe(handle ? resizeCrop(crop, handle, dx, dy, canvas, ratio, smallest) : moveCrop(crop, dx, dy, canvas));
  };

  const choose = (id: string) => {
    setPicked(id);
    const next = choices.find((item) => item.id === id);
    if (next && crop) reframe(next.value === "original" ? largestCrop(canvas, canvas.width / canvas.height) : reshapeCrop(crop, ratioFor(next, canvas), canvas));
  };

  const turn = (step: 1 | -1) => {
    if (!natural || !crop) return;
    const next = turnCrop(crop, step, natural);
    const size = turned(natural, next.turns);
    commit({ ...next, ...reshapeCrop(next, ratioFor(choice, size), size) });
  };

  const measure = (side: "width" | "height", amount: number) => {
    if (!crop) return;
    const most = side === "width" ? canvas.width : canvas.height;
    const size = clamp(amount, Math.min(smallest, most), most);
    const width = side === "width" ? size : ratio ? size * ratio : crop.width;
    const height = side === "height" ? size : ratio ? size / ratio : crop.height;
    // 锁了比例时另一边可能超出，一起缩回来
    const shrink = Math.min(1, canvas.width / width, canvas.height / height);
    const next = { width: width * shrink, height: height * shrink };
    reframe(moveCrop({ x: crop.x + (crop.width - next.width) / 2, y: crop.y + (crop.height - next.height) / 2, ...next }, 0, 0, canvas));
  };

  // 比例也回到开始时那一种，不然整张图回不来
  const reset = () => {
    if (!natural) return;
    const first = choices.find((item) => item.id === defaultRatio) ?? choices[0];
    setPicked(first.id);
    commit(fresh(natural, first));
  };

  const apply = async () => {
    if (!crop || !onApply || work === "busy") return;
    if (onKeep && natural && isWhole(crop, natural)) return onKeep();
    setWork("busy");
    try {
      await onApply(await renderCrop(src, crop, { round, ...output }), crop);
      setWork("idle");
    } catch {
      setWork("failed");
    }
  };

  const busy = work === "busy";
  const box = crop && { left: crop.x * scale, top: crop.y * scale, width: crop.width * scale, height: crop.height * scale };
  const size = crop && words.cropSize(Math.round(crop.width), Math.round(crop.height));

  return (
    <div ref={ref} className={cx("du-media-crop", className)} style={style} aria-busy={busy || undefined}>
      <div ref={stage.ref} className="du-media-crop-stage">
        <div className="du-media-crop-sheet" style={{ width: canvas.width * scale, height: canvas.height * scale }}>
          <div className="du-media-crop-view">
            {!failed && (
              <img key={`${attempt}:${src}`} src={src} alt={alt} draggable={false} data-ready={natural ? "" : undefined}
                onLoad={({ currentTarget: image }) => setLoaded({ src, size: { width: image.naturalWidth || 800, height: image.naturalHeight || 600 } })}
                onError={() => setLoaded({ src })}
                style={crop && natural ? {
                  width: natural.width * scale,
                  height: natural.height * scale,
                  transform: `translate(-50%, -50%) rotate(${crop.tilt}deg) scale(${coverScale(canvas, crop.tilt)}) rotate(${crop.turns * 90}deg) scale(${crop.flipX ? -1 : 1}, ${crop.flipY ? -1 : 1})`,
                } : undefined} />
            )}
            {box && <div className="du-media-crop-shade" data-round={round ? "" : undefined} style={box} />}
          </div>
          {box && (
            <div className="du-media-crop-box" style={box}>
              <div className="du-media-crop-body" tabIndex={0} role="group" aria-label={`${words.cropBox}，${size}`} aria-describedby={hint}
                data-round={round ? "" : undefined} onKeyDown={(event) => keys(event, null)} {...drag}>
                <i /><i /><i /><i />
              </div>
              {handles.map((handle) => (
                <button key={handle} type="button" className="du-media-crop-handle" data-handle={handle} aria-label={`${words.cropHandle(handle)}，${size}`}
                  disabled={busy} onKeyDown={(event) => keys(event, handle)} {...drag} />
              ))}
            </div>
          )}
        </div>
        {!natural && !failed && <Waiting label={words.loading} />}
        {failed && (
          <Empty icon={<Icon name="broken" size="xl" />} tone="danger" actions={(
            <Button size="sm" onClick={() => { setLoaded(undefined); setAttempt((old) => old + 1); }}>{words.retry}</Button>
          )} title={words.pictureFailed} />
        )}
        <span id={hint} className="du-foundation-hidden">{words.cropKeys}</span>
      </div>

      <div className="du-media-crop-tools">
        {choices.length > 1 && (
          <Segments size="sm" label={words.ratio} value={picked} disabled={!crop || busy} onChange={choose}
            options={choices.map((item): SegmentOption => ({ value: item.id, label: item.label }))} />
        )}
        {adjust && (
          <div className="du-media-crop-adjust">
            <IconButton icon="rotateLeft" label={words.rotateLeft} disabled={!crop || busy} onClick={() => turn(-1)} />
            <IconButton icon="rotateRight" label={words.rotateRight} disabled={!crop || busy} onClick={() => turn(1)} />
            <IconButton icon="flip" label={words.flipX} disabled={!crop || busy} onClick={() => crop && natural && commit(flipCrop(crop, "x", natural))} />
            <IconButton icon={<Icon name="flip" size="lg" style={{ rotate: "90deg" }} />} label={words.flipY} disabled={!crop || busy} onClick={() => crop && natural && commit(flipCrop(crop, "y", natural))} />
            <span className="du-media-pipe" />
            <span className="du-media-crop-tilt">
              <Range label={words.tilt} min={-45} max={45} step={0.5} rest={0} value={crop?.tilt ?? 0} text={`${crop?.tilt ?? 0}°`} disabled={!crop || busy}
                onChange={(tilt) => crop && commit({ ...crop, tilt })} />
              <output>{(crop?.tilt ?? 0).toFixed(1)}°</output>
            </span>
          </div>
        )}
      </div>

      <div className="du-media-crop-foot">
        <div className="du-media-crop-size">
          <Measure label={words.width} value={crop?.width} disabled={busy} onCommit={(amount) => measure("width", amount)} />
          <span aria-hidden="true">×</span>
          <Measure label={words.height} value={crop?.height} disabled={busy} onCommit={(amount) => measure("height", amount)} />
          {end}
        </div>
        <div className="du-media-crop-acts">
          <Button variant="ghost" disabled={!natural || busy} onClick={reset}>{words.reset}</Button>
          {onCancel && <Button disabled={busy} onClick={onCancel}>{words.cancel}</Button>}
          {onApply && (
            <Button variant="solid" busy={busy} busyLabel={words.applying} disabled={!crop} onClick={apply}>{words.apply}</Button>
          )}
        </div>
      </div>
      {work === "failed" && <p className="du-media-note" role="alert">{words.cropFailed}</p>}
    </div>
  );
}

/** 写数字的小框：回车或离开时生效，写错了退回原来的数。 */
function Measure({ label, value, disabled, onCommit }: { label: string; value?: number; disabled?: boolean; onCommit: (value: number) => void }) {
  const [draft, setDraft] = useState<string>();
  const shown = value === undefined ? "" : String(Math.round(value));
  const settle = () => {
    const amount = Number(draft);
    if (draft?.trim() && Number.isFinite(amount) && amount > 0 && draft !== shown) onCommit(Math.round(amount));
    setDraft(undefined);
  };
  return (
    <label className="du-media-measure">
      <span>{label}</span>
      <input inputMode="numeric" value={draft ?? shown} disabled={disabled || value === undefined} onChange={(event) => setDraft(event.currentTarget.value)}
        onFocus={(event) => event.currentTarget.select()} onBlur={settle}
        onKeyDown={(event) => {
          if (isComposing(event)) return;
          if (event.key === "Enter") settle();
          else if (event.key === "Escape" && draft !== undefined) {
            event.stopPropagation();
            setDraft(undefined);
          }
        }} />
    </label>
  );
}
