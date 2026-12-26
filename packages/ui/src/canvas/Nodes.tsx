import { useState } from "react";
import { type IconSource } from "../foundation/Icon.tsx";
import { cx, Icon, renderIcon } from "./base.ts";
import { simplify, smoothPath, unionRects } from "./geometry.ts";
import { InlineText } from "./InlineText.tsx";
import type { CanvasNodeKind, CanvasNodeKinds, CanvasNodeProps, CanvasTone, NewCanvasNode, Point } from "./types.ts";
import { useCanvasWords } from "./words.ts";
import "./canvas.css";

export interface CardData {
  title: string;
  description?: string;
  icon?: IconSource;
  tone?: CanvasTone;
  /** 底部的一行小字，比如时间、来源、负责人。 */
  meta?: string;
  /** 进展。文字由 stateText 说，颜色和记号只是陪衬。 */
  state?: "waiting" | "busy" | "done" | "problem";
  stateText?: string;
}

const stateIcons = { waiting: "circleDashed", busy: "circleHalf", done: "success", problem: "alert" } as const;

function CardNode({ node, editing, update, finishEditing }: CanvasNodeProps<CardData>) {
  const w = useCanvasWords();
  const { title, description, icon, tone = "neutral", meta, state, stateText } = node.data;
  return (
    <div className="du-canvas-card" data-tone={tone}>
      <div className="du-canvas-card-head">
        {icon && <span className="du-canvas-card-icon">{renderIcon(icon, "md")}</span>}
        <InlineText className="du-canvas-card-title" value={title} editing={editing} label={w.title} placeholder={w.writeTitle}
          onCommit={(text) => update({ title: text.trim() })} onFinish={finishEditing} />
      </div>
      {description && <p className="du-canvas-card-description">{description}</p>}
      {(meta || state) && (
        <div className="du-canvas-card-foot">
          {state && (
            <span className="du-canvas-card-state" data-state={state}>
              <Icon name={stateIcons[state]} size="sm" />
              {stateText ?? w.states[state]}
            </span>
          )}
          {meta && <span className="du-canvas-card-meta">{meta}</span>}
        </div>
      )}
    </div>
  );
}

export interface NoteData {
  text: string;
  author?: string;
  tone?: CanvasTone;
}

function NoteNode({ node, selected, editing, update, finishEditing }: CanvasNodeProps<NoteData>) {
  const { text, author, tone = "sand" } = node.data, w = useCanvasWords();
  return (
    <div className="du-canvas-note" data-tone={tone} data-canvas-scroll={selected && node.height !== undefined ? "" : undefined}>
      <InlineText value={text} editing={editing} multiline label={w.kinds.note} placeholder={w.writeNote}
        onCommit={(next) => update({ text: next })} onFinish={finishEditing} />
      {author && <span className="du-canvas-note-author">{author}</span>}
    </div>
  );
}

export interface TextData {
  text: string;
  size?: "body" | "heading";
  tone?: CanvasTone;
}

function TextNode({ node, editing, update, finishEditing }: CanvasNodeProps<TextData>) {
  const { text, size = "body", tone } = node.data, w = useCanvasWords();
  return (
    <div className="du-canvas-words" data-size={size} data-tone={tone}>
      <InlineText value={text} editing={editing} multiline={size === "body"} label={w.kinds.text} placeholder={w.writeNote}
        onCommit={(next) => update({ text: next })} onFinish={finishEditing} />
    </div>
  );
}

export interface ShapeData {
  text?: string;
  shape: "rectangle" | "ellipse" | "diamond";
  tone?: CanvasTone;
}

const shapeSize = { width: 148, height: 84 };

function ShapeNode({ node, editing, update, finishEditing }: CanvasNodeProps<ShapeData>) {
  const { text = "", shape, tone = "neutral" } = node.data, w = useCanvasWords();
  const width = node.width ?? shapeSize.width;
  const height = node.height ?? shapeSize.height;
  const inset = 1;
  return (
    <div className="du-canvas-shape" data-shape={shape} data-tone={tone}>
      <svg className="du-canvas-shape-line" width={width} height={height} aria-hidden="true">
        {shape === "rectangle" && <rect x={inset} y={inset} width={width - inset * 2} height={height - inset * 2} rx={8} />}
        {shape === "ellipse" && <ellipse cx={width / 2} cy={height / 2} rx={width / 2 - inset} ry={height / 2 - inset} />}
        {shape === "diamond" && (
          <polygon points={`${width / 2},${inset} ${width - inset},${height / 2} ${width / 2},${height - inset} ${inset},${height / 2}`} />
        )}
      </svg>
      <div className="du-canvas-shape-words">
        <InlineText value={text} editing={editing} label={w.shapeText}
          onCommit={(next) => update({ text: next })} onFinish={finishEditing} />
      </div>
    </div>
  );
}

export interface FrameData {
  title: string;
  tone?: CanvasTone;
}

function FrameNode({ node, editing, update, finishEditing }: CanvasNodeProps<FrameData>) {
  const { title, tone = "neutral" } = node.data, w = useCanvasWords();
  return (
    <div className="du-canvas-frame" data-tone={tone}>
      <InlineText className="du-canvas-frame-title" value={title} editing={editing} label={w.frameTitle} placeholder={w.kinds.frame}
        onCommit={(text) => update({ title: text.trim() })} onFinish={finishEditing} />
    </div>
  );
}

export interface ImageData {
  src: string;
  /** 看不见图时读到的话。 */
  alt: string;
  caption?: string;
}

function ImageNode({ node }: CanvasNodeProps<ImageData>) {
  const { src, alt, caption } = node.data, w = useCanvasWords();
  const [seen, setSeen] = useState<{ src: string; result: "ready" | "failed" } | null>(null);
  const result = seen?.src === src ? seen.result : "loading";
  return (
    <figure className="du-canvas-image" data-state={result}>
      {result === "failed" ? (
        <span className="du-canvas-image-failed"><Icon name="image" size="lg" />{w.imageFailed}</span>
      ) : (
        <img src={src} alt={alt} draggable={false}
          onLoad={() => setSeen({ src, result: "ready" })} onError={() => setSeen({ src, result: "failed" })} />
      )}
      {caption && <figcaption>{caption}</figcaption>}
    </figure>
  );
}

export interface InkData {
  /** 相对左上角的点，按画下时的尺寸记。 */
  points: readonly (readonly [number, number])[];
  width: number;
  height: number;
  tone?: CanvasTone;
}

function InkNode({ node }: CanvasNodeProps<InkData>) {
  const { points, width, height, tone = "accent" } = node.data;
  const scaleX = (node.width ?? width) / Math.max(width, 1);
  const scaleY = (node.height ?? height) / Math.max(height, 1);
  return (
    <svg className="du-canvas-ink" data-tone={tone} width={node.width ?? width} height={node.height ?? height} aria-hidden="true">
      <path d={smoothPath(points.map(([x, y]) => ({ x: x * scaleX, y: y * scaleY })))} />
    </svg>
  );
}

const inkPad = 4;

/** 一串世界坐标的点收成一笔。 */
export function inkFromPoints(points: readonly Point[], tone: CanvasTone = "accent"): NewCanvasNode<InkData> | null {
  const kept = simplify(points, 0.8);
  const bounds = unionRects(kept.map((point) => ({ ...point, width: 0, height: 0 })));
  if (!bounds || points.length < 2) return null;
  const width = bounds.width + inkPad * 2;
  const height = bounds.height + inkPad * 2;
  return {
    type: "ink",
    x: bounds.x - inkPad,
    y: bounds.y - inkPad,
    width,
    height,
    data: {
      tone, width, height,
      points: kept.map((point) => [
        Math.round((point.x - bounds.x + inkPad) * 10) / 10, Math.round((point.y - bounds.y + inkPad) * 10) / 10,
      ] as const),
    },
  };
}

export const cardKind: CanvasNodeKind<CardData> = {
  component: CardNode, label: (w) => w.kinds.card, resize: "width", editable: true, tones: true,
  minSize: { width: 140, height: 44 }, defaultSize: { width: 220, height: 84 },
};
export const noteKind: CanvasNodeKind<NoteData> = {
  component: NoteNode, label: (w) => w.kinds.note, resize: "both", editable: true, tones: true,
  minSize: { width: 100, height: 64 }, defaultSize: { width: 180, height: 120 },
};
export const textKind: CanvasNodeKind<TextData> = {
  component: TextNode, label: (w) => w.kinds.text, resize: "width", editable: true, tones: true, connectable: false,
  minSize: { width: 48, height: 24 }, defaultSize: { width: 120, height: 28 },
  isEmpty: (data) => !data.text.trim(),
};
export const shapeKind: CanvasNodeKind<ShapeData> = {
  component: ShapeNode, label: (w) => w.kinds.shape, resize: "both", editable: true, tones: true,
  minSize: { width: 48, height: 36 }, defaultSize: shapeSize,
};
export const frameKind: CanvasNodeKind<FrameData> = {
  component: FrameNode, label: (w) => w.kinds.frame, container: true, resize: "both", editable: true, tones: true, connectable: false,
  minSize: { width: 160, height: 120 }, defaultSize: { width: 420, height: 280 },
};
export const imageKind: CanvasNodeKind<ImageData> = {
  component: ImageNode, label: (w) => w.kinds.image, resize: "both", keepRatio: true,
  minSize: { width: 64, height: 48 }, defaultSize: { width: 240, height: 160 },
};
export const inkKind: CanvasNodeKind<InkData> = {
  component: InkNode, label: (w) => w.kinds.ink, resize: "both", tones: true, connectable: false,
  minSize: { width: 12, height: 12 }, defaultSize: { width: 80, height: 80 },
};

export const standardKinds: CanvasNodeKinds = {
  card: cardKind, note: noteKind, text: textKind, shape: shapeKind, frame: frameKind, image: imageKind, ink: inkKind,
};

export function UnknownNode({ type }: { type: string }) {
  return <div className={cx("du-canvas-card", "du-canvas-unknown")}><Icon name="help" size="md" />{useCanvasWords().unknownKind(type)}</div>;
}
