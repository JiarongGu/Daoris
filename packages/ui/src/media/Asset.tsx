import type { RootProps } from "../foundation/utils.ts";
import { Badge } from "../foundation/Status.tsx";
import { useMemo, type CSSProperties, type KeyboardEvent, type ReactNode } from "react";
import { Icon, kindIcons } from "./core/Icons.tsx";
import { Button, IconButton } from "../foundation/Button.tsx";
import { ProgressBar } from "../foundation/Loading.tsx";
import { AudioPlayer } from "./AudioPlayer.tsx";
import { Waiting } from "./Controls.tsx";
import type { MediaAsset } from "./core/asset.ts";
import type { MediaDeck } from "./core/deck.ts";
import { cx } from "./core/hooks.ts";
import { resample, type Peaks } from "./core/peaks.ts";
import { formatBytes, formatTime } from "./core/time.ts";
import { useMediaWords } from "./core/words.tsx";
import { VideoPlayer, type PaintFrame } from "./VideoPlayer.tsx";
import { ZoomPane } from "./ZoomPane.tsx";
import "./styles/base.css";
import { Empty } from "../foundation/Empty.tsx";
import "./styles/asset.css";

export interface AssetCardProps extends RootProps {
  asset: MediaAsset;
  /** tile：缩略图在上，用于网格；row：一行，用于列表和附件。 */
  layout?: "tile" | "row";
  selected?: boolean;
  onOpen?: (asset: MediaAsset) => void;
  onRetry?: (asset: MediaAsset) => void;
  onRemove?: (asset: MediaAsset) => void;
}

/** 名字太长时截中间，扩展名始终看得见。 */
function Name({ name }: { name: string }) {
  const dot = name.lastIndexOf(".");
  const cut = dot > 0 && name.length - dot <= 6 ? Math.max(0, dot - 4) : Math.max(0, name.length - 6);
  return <span className="du-media-name" title={name}><span>{name.slice(0, cut)}</span><span>{name.slice(cut)}</span></span>;
}

/** 名字下面的一行：尺寸或时长，再加大小。 */
function useSummary(asset: MediaAsset): string {
  const words = useMediaWords();
  const { status = "ready", kind, width, height, duration, bytes, progress = 0, error } = asset;
  if (status === "loading") return words.assetLoading;
  if (status === "uploading") return words.assetUploading(Math.round(progress * 100));
  if (status === "failed") return error ?? words.assetFailed;
  if (status === "missing") return error ?? words.assetMissing;
  const facts = [
    duration !== undefined && formatTime(duration),
    width && height && kind === "image" && `${width} × ${height}`,
    bytes !== undefined && formatBytes(bytes),
  ].filter(Boolean);
  return facts.join(" · ") || words.kinds[kind];
}

function MiniWave({ peaks, bars }: { peaks: Peaks; bars: number }) {
  const path = useMemo(() => resample(peaks, bars).map((level, index) => {
    const half = Math.max(0.01, level * 14);
    return `M${index * 4 + 1} ${16 - half}v${half * 2}`;
  }).join(""), [peaks, bars]);
  return <svg className="du-media-mini" viewBox={`0 0 ${bars * 4 - 2} 32`} aria-hidden="true"><path d={path} strokeWidth="2" strokeLinecap="round" /></svg>;
}

function Thumb({ asset, small }: { asset: MediaAsset; small: boolean }) {
  const { status = "ready", kind, thumb, src, peaks, duration } = asset;
  const usable = status === "ready" || status === "uploading";
  const picture = usable ? thumb ?? (kind === "image" ? src : undefined) : undefined;
  return (
    <span className="du-media-asset-thumb" data-kind={kind} data-status={status}>
      {picture ? <img src={picture} alt="" loading="lazy" decoding="async" draggable={false} />
        : usable && kind === "audio" && peaks ? <MiniWave peaks={peaks} bars={small ? 8 : 28} />
          : status === "loading" ? null
            : usable && kind === "video" && src ? <video src={`${src}#t=0.1`} preload="metadata" muted playsInline tabIndex={-1} aria-hidden="true" />
              : <Icon name={status === "failed" ? "warning" : status === "missing" ? "broken" : kindIcons[kind]} size={small ? "lg" : "xl"} />}
      {!small && usable && kind !== "image" && kind !== "other" && (
        <Badge size="sm" variant="media" className="du-media-badge" icon={<Icon name={kindIcons[kind]} size="xs" />}>{duration !== undefined && formatTime(duration)}</Badge>
      )}
    </span>
  );
}

/** 一份素材的卡片。传输中、失败和丢失都有样子，也都有出路。 */
export function AssetCard({ asset, layout = "tile", selected, onOpen, onRetry, onRemove, className, style, ref }: AssetCardProps) {
  const words = useMediaWords();
  const summary = useSummary(asset);
  const { status = "ready", progress = 0 } = asset;
  const bad = status === "failed" || status === "missing";
  const face = (
    <>
      <Thumb asset={asset} small={layout === "row"} />
      <span className="du-media-asset-text">
        <Name name={asset.name} />
        <small role={bad ? "alert" : undefined} title={summary}>{summary}</small>
      </span>
    </>
  );
  const keys = (event: KeyboardEvent) => {
    if ((event.key === "Delete" || event.key === "Backspace") && onRemove && !event.defaultPrevented) {
      event.preventDefault();
      onRemove(asset);
    }
  };
  return (
    <div ref={ref} className={cx("du-media-asset", className)} style={style} data-layout={layout} data-bad={bad ? "" : undefined} data-selected={selected ? "" : undefined} onKeyDown={keys}>
      {onOpen && !bad
        ? <button type="button" className="du-media-asset-main" aria-pressed={selected} disabled={status === "loading"} onClick={() => onOpen(asset)}>{face}</button>
        : <div className="du-media-asset-main">{face}</div>}
      {(onRemove || (bad && onRetry)) && (
        <span className="du-media-asset-acts">
          {bad && onRetry && <IconButton size="sm" icon="rotateLeft" label={`${words.retry} ${asset.name}`} onClick={() => onRetry(asset)} />}
          {onRemove && <IconButton size="sm" icon="close" label={`${words.remove} ${asset.name}`} onClick={() => onRemove(asset)} />}
        </span>
      )}
      {status === "uploading" && <ProgressBar size="sm" className="du-media-asset-progress" label={asset.name} value={Math.round(progress * 100)} />}
    </div>
  );
}

export interface AssetPreviewProps {
  /** 不给就显示“选一个素材”。 */
  asset?: MediaAsset | null;
  /** 音视频用的播放机，好让外面的字幕稿和它同步。 */
  deck?: MediaDeck;
  /** 视频画面由代码画时给。 */
  paint?: PaintFrame;
  /** 标题右边的操作，例如下载、加入会话。 */
  actions?: ReactNode;
  /** 追加在信息表后面的几行。 */
  facts?: readonly { label: string; value: ReactNode }[];
  /** 显示信息表。默认显示。 */
  details?: boolean;
  onRetry?: (asset: MediaAsset) => void;
  empty?: ReactNode;
  className?: string;
  style?: CSSProperties;
}

/** 打开一份素材：图片能缩放，音频有波形，视频有全套控制，其余说明为什么看不了。 */
export function AssetPreview({ asset, deck, paint, actions, facts = [], details = true, onRetry, empty, className, style }: AssetPreviewProps) {
  const words = useMediaWords();
  if (!asset) {
    return <div className={cx("du-media-preview", className)} style={style}><div className="du-media-preview-body">{empty ?? <Empty icon="image" title={words.assetNone} />}</div></div>;
  }
  const { status = "ready", kind, src, name } = asset;
  const rows: { label: string; value: ReactNode }[] = [
    { label: words.factType, value: asset.type ?? words.kinds[kind] },
    ...(asset.width && asset.height ? [{ label: words.factDimensions, value: `${asset.width} × ${asset.height}` }] : []),
    ...(asset.duration === undefined ? [] : [{ label: words.factDuration, value: formatTime(asset.duration) }]),
    ...(asset.bytes === undefined ? [] : [{ label: words.factSize, value: formatBytes(asset.bytes) }]),
    ...(asset.added ? [{ label: words.factAdded, value: asset.added }] : []),
    ...facts,
  ];

  const body = () => {
    if (status === "loading") return <Waiting label={words.assetLoading} />;
    if (status === "failed" || status === "missing") {
      return (
        <Empty icon={<Icon name={status === "missing" ? "broken" : "warning"} size="xl" />} tone="danger" actions={onRetry && <Button size="sm" onClick={() => onRetry(asset)}>{words.retry}</Button>} title={asset.error ?? (status === "missing" ? words.assetMissing : words.assetFailed)} />
      );
    }
    // 换素材时整个换新，缩放和进度不会串到下一份上
    if (kind === "image") return <ZoomPane key={asset.id} src={src} alt={name} width={asset.width} height={asset.height} />;
    if (kind === "audio") return <AudioPlayer key={asset.id} src={src} title={name} deck={deck} peaks={asset.peaks} duration={asset.duration} artwork={asset.thumb} />;
    if (kind === "video") {
      return (
        <VideoPlayer key={asset.id} src={src} title={name} poster={asset.thumb} deck={deck} paint={paint} tracks={asset.tracks}
          ratio={asset.width && asset.height ? asset.width / asset.height : undefined} />
      );
    }
    return <Empty icon="file" title={words.assetNoPreview} />;
  };

  return (
    <section className={cx("du-media-preview", className)} style={style} aria-label={name}>
      <header><Icon name={kindIcons[kind]} size="lg" /><h3><Name name={name} /></h3>{actions && <div>{actions}</div>}</header>
      <div className="du-media-preview-body" data-kind={status === "ready" || status === "uploading" ? kind : undefined}>{body()}</div>
      {details && <dl>{rows.map((row) => <div key={row.label}><dt>{row.label}</dt><dd>{row.value}</dd></div>)}</dl>}
    </section>
  );
}
