import type { RootProps } from "../foundation/utils.ts";
import { Badge } from "../foundation/status.tsx";
import { Icon } from "./core/icons.tsx";
import { useState, type CSSProperties, type ReactNode } from "react";
import { Button } from "../foundation/button.tsx";
import { ProgressBar } from "../foundation/loading.tsx";
import { cx } from "./core/hooks.ts";
import { useMediaWords } from "./core/words.tsx";
import "./styles/base.css";
import { Empty } from "../foundation/empty.tsx";
import "./styles/picture.css";

export interface PictureProps extends RootProps<HTMLElement> {
  /** 图片地址。还在生成或还没传完时不给，画面保持等待的样子。 */
  src?: string;
  /** 看不见图时读到的话；纯装饰传空字符串。 */
  alt: string;
  /** 原始宽高，用来在图到之前占好位置，避免版面跳动。 */
  width?: number;
  height?: number;
  /** 强制的宽高比，例如 16 / 9；不给就用原始宽高。 */
  ratio?: number;
  fit?: "cover" | "contain";
  /** 裁切时保住哪里，CSS object-position。 */
  focus?: string;
  /** 图还没到时的底色，最好取自画面。 */
  tint?: string;
  /** 很小的预览图，先模糊显示。 */
  preview?: string;
  /** 0 到 1，正在生成或上传的进度。 */
  progress?: number;
  /** 等待时说的话。 */
  pendingText?: string;
  caption?: ReactNode;
  /** 右下角的一小段字。 */
  badge?: ReactNode;
  /** 立即加载；默认滚到附近才加载。 */
  eager?: boolean;
  /** 给了就可以点开。 */
  onOpen?: () => void;
  onLoad?: (size: { width: number; height: number }) => void;
  onFail?: () => void;
}

/** 一张图，从等待、加载到失败重试都有样子。 */
export function Picture({
  src, alt, width, height, ratio, fit = "cover", focus, tint, preview, progress, pendingText, caption, badge, eager,
  onOpen, onLoad, onFail, className, style, ref,
}: PictureProps) {
  const words = useMediaWords();
  const [attempt, setAttempt] = useState(0);
  const [settled, setSettled] = useState<{ token: string; ok: boolean }>();
  // 换了地址或按了重试，旧的结果自动作废
  const token = `${attempt}:${src ?? ""}`;
  const phase = !src ? "pending" : settled?.token !== token ? "loading" : settled.ok ? "ready" : "failed";
  const shape = ratio ?? (width && height ? width / height : undefined);

  const inside = (
    <>
      {preview && phase !== "ready" && phase !== "failed" && <img className="du-media-picture-preview" src={preview} alt="" aria-hidden="true" />}
      {src && phase !== "failed" && (
        <img key={token} className="du-media-picture-image" src={src} alt={alt} width={width} height={height} draggable={false}
          loading={eager ? "eager" : "lazy"} decoding="async" style={{ objectFit: fit, objectPosition: focus }}
          onLoad={(event) => {
            setSettled({ token, ok: true });
            onLoad?.({ width: event.currentTarget.naturalWidth, height: event.currentTarget.naturalHeight });
          }}
          onError={() => {
            setSettled({ token, ok: false });
            onFail?.();
          }} />
      )}
      {phase === "pending" && (
        <span className="du-media-picture-wait" role="status">
          {pendingText ?? words.picturePending}
          {progress !== undefined && <ProgressBar size="sm" label={pendingText ?? words.picturePending} value={Math.round(progress * 100)} />}
        </span>
      )}
      {badge && phase === "ready" && <Badge size="sm" variant="media" className="du-media-badge">{badge}</Badge>}
    </>
  );
  const frame = {
    className: "du-media-picture-frame",
    "data-phase": phase,
    style: { aspectRatio: shape, backgroundColor: phase === "failed" ? undefined : tint } as CSSProperties,
  };

  return (
    <figure ref={ref} className={cx("du-media-picture", className)} style={style}>
      {phase === "failed" ? (
        <div {...frame}>
          <Empty icon={<Icon name="broken" size="xl" />} tone="danger" actions={<Button size="sm" onClick={() => setAttempt((old) => old + 1)}>{words.retry}</Button>} title={<>{words.pictureFailed}
            {alt && <small>{alt}</small>}</>} />
        </div>
      ) : onOpen && src ? (
        // 加载前后是同一个按钮，换成别的元素会让图重新来一遍
        <button type="button" {...frame} disabled={phase !== "ready"} aria-label={words.openPicture(alt)} onClick={onOpen}>{inside}</button>
      ) : (
        <div {...frame}>{inside}</div>
      )}
      {caption && <figcaption>{caption}</figcaption>}
    </figure>
  );
}
