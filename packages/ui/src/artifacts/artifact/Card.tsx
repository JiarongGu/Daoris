import type { RootProps } from "../../foundation/utils.ts";
import { useFileWords } from "../../files/words.ts";
import type { ReactNode } from "react";
import { useAct } from "../core/act.ts";
import { Button, cx, IconButton } from "../core/foundation.ts";
import type { ArtifactKind, ArtifactStatus, GenerationProgress } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import { KindMark, useKind } from "./KindMark.tsx";
import { Menu, type MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { ProgressBar } from "../../foundation/Loading.tsx";
import "./card.css";

export interface ArtifactCardProps extends RootProps<HTMLElement> {
  title: string;
  kind: ArtifactKind;
  /** 语言或格式，跟在种类后面。 */
  format?: string | undefined;
  status?: ArtifactStatus | undefined;
  /** 这张卡片说的是第几版。 */
  version?: number | undefined;
  /** 后来又有了更新的版本，提醒这张卡片对应的是旧的。 */
  outdated?: boolean | undefined;
  progress?: GenerationProgress | undefined;
  /** 失败或被拦下的原因。 */
  error?: string | undefined;
  /** 代替默认说明的一行字。 */
  description?: ReactNode;
  /** 小纸片里的画面。不给就画种类图标。 */
  thumbnail?: ReactNode;
  /** 旁边的工作台正开着它。 */
  current?: boolean | undefined;
  size?: "sm" | "md" | undefined;
  onOpen?: (() => void) | undefined;
  onStop?: (() => unknown) | undefined;
  onRetry?: (() => unknown) | undefined;
  onResume?: (() => unknown) | undefined;
  menu?: MenuEntryList | undefined;
}

/** 对话里的一张产物卡片：整张可以点开，右侧放当下最该做的那一件事。 */
export function ArtifactCard({
  title, kind, format, status = "ready", version, outdated, progress, error, description, thumbnail, current, size = "md",
  onOpen, onStop, onRetry, onResume, menu = [], className, style, ref,
}: ArtifactCardProps) {
  const t = useArtifactWords(), v = useFileWords();
  const look = useKind(kind);
  const act = useAct((work: () => unknown) => work());
  const said = act.error ?? error;
  const line = status === "generating"
    ? <><span className="du-artifacts-shimmer">{progress?.label ?? t.card.generating}</span>{progress?.description && <span>{progress.description}</span>}</>
    : status === "failed" || (status === "blocked") || act.error
      ? <span className="du-artifacts-card-problem">{said ?? (status === "blocked" ? t.card.blocked : t.card.failed)}</span>
      : status === "stopped"
        ? <span>{t.card.stopped}</span>
        : description ?? <>{!(outdated && version !== undefined) && <span>{[look.label, format].filter(Boolean).join(" · ")}</span>}{version !== undefined && <span>{v.version.number(version)}{outdated && ` · ${t.card.outdated}`}</span>}</>;

  return (
    <article style={style} ref={ref} className={cx("du-artifacts-card", `du-artifacts-card-${size}`, className)} data-status={status} data-active={current || undefined} data-still={!onOpen || undefined}>
      <span aria-hidden="true" className="du-artifacts-card-stand">
        <span className="du-artifacts-card-sheet">{thumbnail ?? <KindMark kind={kind} size={size === "sm" ? "sm" : "md"} />}</span>
      </span>
      <div className="du-artifacts-card-text">
        {onOpen
          ? <button type="button" className="du-artifacts-card-open" aria-expanded={current} onClick={onOpen}>{title}</button>
          : <strong className="du-artifacts-card-name">{title}</strong>}
        <p aria-live={status === "generating" ? "off" : "polite"}>{line}</p>
      </div>
      <div className="du-artifacts-card-acts">
        {status === "generating" && onStop && <IconButton icon="stop" label={t.card.stop} size="sm" busy={act.busy} onClick={() => void act.run(onStop)} />}
        {status === "failed" && onRetry && <Button size="sm" icon="refresh" busy={act.busy} onClick={() => void act.run(onRetry)}>{t.card.retry}</Button>}
        {status === "stopped" && onResume && <Button size="sm" icon="play" busy={act.busy} onClick={() => void act.run(onResume)}>{t.card.resume}</Button>}
        <Menu label={t.common.actionsOf(title)} entries={menu} align="end" trigger={<IconButton icon="more" label={t.common.moreActions} size="sm" />} />
      </div>
      {status === "generating" && <ProgressBar size="sm" max={1} className="du-artifacts-card-meter" label={t.card.progressOf(title)} value={progress?.value} />}
    </article>
  );
}
