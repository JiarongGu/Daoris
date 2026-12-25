import { useRef, useState, type KeyboardEvent } from "react";
import { useAct } from "../core/act.ts";
import { findVersion, versionNumber } from "../core/format.ts";
import { Button, cx, Icon, IconButton, Badge } from "../core/foundation.ts";
import { Byline, EditableTitle } from "../core/parts.tsx";
import type { ArtifactVersion } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import { Menu, type MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Empty } from "../../foundation/empty.tsx";
import "./versions.css";

export interface VersionStepperProps {
  versions: readonly ArtifactVersion[];
  /** 正在看的版本。不给就是最新的。 */
  value?: string | undefined;
  onChange: (id: string) => void;
  /** 菜单底部多一项“版本历史”。 */
  onOpenHistory?: (() => void) | undefined;
  size?: "xs" | "sm" | undefined;
}

/** 前一版、后一版，中间点开能直接跳到任何一版。只有一版时不出现。 */
export function VersionStepper({ versions, value, onChange, onOpenHistory, size = "sm" }: VersionStepperProps) {
  const t = useArtifactWords();
  const spot = findVersion(versions, value);
  if (versions.length < 2 || !spot.version) return null;
  const recent = [...versions].reverse().slice(0, 12);
  const entries: MenuEntryList = [
    ...recent.map((version) => ({
      id: version.id,
      label: [t.version.number(versionNumber(versions, version)), version.name].filter(Boolean).join(" · "),
      description: version.summary,
      checked: version === spot.version,
      onSelect: () => onChange(version.id),
    })),
    onOpenHistory && { type: "separator" },
    onOpenHistory && { id: "history", label: t.version.all(versions.length), icon: "history", onSelect: onOpenHistory },
  ];
  return (
    <div role="group" aria-label={t.version.title} className="du-artifacts-stepper">
      <IconButton icon="chevronLeft" label={t.version.previous} shortcut="alt+," size={size} disabled={!spot.previous} onClick={() => { if (spot.previous) onChange(spot.previous.id); }} />
      <Menu label={t.version.title} align="center" entries={entries} trigger={
        <button type="button" className="du-artifacts-stepper-now" aria-label={t.version.nowOf(spot.number, versions.length)}>
          {t.version.number(spot.number)}<span>/ {versions.length}</span>
        </button>
      } />
      <IconButton icon="chevronRight" label={t.version.next} shortcut="alt+." size={size} disabled={!spot.next} onClick={() => { if (spot.next) onChange(spot.next.id); }} />
    </div>
  );
}

export interface VersionNoticeProps {
  versions: readonly ArtifactVersion[];
  value: string | undefined;
  onLatest: () => void;
  onRestore?: ((version: ArtifactVersion) => unknown) | undefined;
  onCompare?: (() => void) | undefined;
}

/** 正在看旧版本时，贴在内容上方的一条。恢复是新建一版，不会丢东西，所以不再追问。 */
export function VersionNotice({ versions, value, onLatest, onRestore, onCompare }: VersionNoticeProps) {
  const t = useArtifactWords();
  const act = useAct(onRestore);
  const spot = findVersion(versions, value);
  const { version } = spot;
  if (!version || spot.latest) return null;
  return (
    <Callout size="sm" tone={act.problem ? "danger" : "info"} icon="history" className="du-artifacts-version-notice" actions={<>
      {onCompare && <Button size="xs" variant="ghost" onClick={onCompare}>{t.version.compareLatest}</Button>}
      {onRestore && <Button size="xs" hint={t.version.restoreHint} busy={act.busy} onClick={() => void act.run(version)}>{t.version.restore}</Button>}
      <Button size="xs" variant="solid" tone="neutral" onClick={onLatest}>{t.version.toLatest}</Button>
    </>}>
      {act.problem ?? t.version.viewingOld(spot.number, versionNumber(versions, versions[versions.length - 1] ?? version))}
    </Callout>
  );
}

export interface VersionHistoryProps {
  versions: readonly ArtifactVersion[];
  value?: string | undefined;
  onChange: (id: string) => void;
  onRestore?: ((version: ArtifactVersion) => unknown) | undefined;
  /** 请求比较。from 是旧的，to 是新的。 */
  onCompare?: ((from: ArtifactVersion, to: ArtifactVersion) => void) | undefined;
  onNameVersion?: ((version: ArtifactVersion, name: string) => unknown) | undefined;
  onDuplicate?: ((version: ArtifactVersion) => unknown) | undefined;
  /** 每一版菜单里另外的动作。 */
  menuFor?: ((version: ArtifactVersion) => MenuEntryList) | undefined;
  /** 还有更早的没取来。 */
  onLoadMore?: (() => unknown) | undefined;
  className?: string | undefined;
}

/** 版本历史，新的在上。方向键上下走，回车查看；每一版说清谁、何时、为什么改。 */
export function VersionHistory({ versions, value, onChange, onRestore, onCompare, onNameVersion, onDuplicate, menuFor, onLoadMore, className }: VersionHistoryProps) {
  const t = useArtifactWords();
  const spot = findVersion(versions, value);
  const latest = versions[versions.length - 1];
  const list = useRef<HTMLOListElement>(null);
  const [naming, setNaming] = useState<string>();
  const act = useAct((work: () => unknown) => work());
  const more = useAct(onLoadMore);

  if (versions.length === 0) return <Empty icon="history" title={t.version.none} description={<p>{t.version.noneText}</p>} />;

  const walk = (event: KeyboardEvent) => {
    const step = event.key === "ArrowDown" ? 1 : event.key === "ArrowUp" ? -1 : 0;
    if (!step || !(event.target as HTMLElement).matches(".du-artifacts-history-open")) return;
    event.preventDefault();
    const all = [...(list.current?.querySelectorAll<HTMLElement>(".du-artifacts-history-open") ?? [])];
    all[all.indexOf(event.target as HTMLElement) + step]?.focus();
  };

  return (
    <div className={cx("du-artifacts-history", className)}>
      {act.problem && <Callout size="sm" tone="danger" onDismiss={act.clear}>{act.problem}</Callout>}
      <ol ref={list} onKeyDown={walk}>
        {[...versions].reverse().map((version) => {
          const number = versionNumber(versions, version);
          const isLatest = version === latest;
          const on = version === spot.version;
          const from = version.restoredFrom ? versions.find((other) => other.id === version.restoredFrom) : undefined;
          const older = versions[versions.indexOf(version) - 1];
          const entries: MenuEntryList = [
            onRestore && !isLatest && { id: "restore", label: t.version.restore, description: t.version.restoreHint, icon: "undo", onSelect: () => act.run(() => onRestore(version)) },
            onCompare && latest && !isLatest && { id: "compare-latest", label: t.version.compareLatest, icon: "diff", onSelect: () => onCompare(version, latest) },
            onCompare && older && { id: "compare-previous", label: t.version.comparePrevious, icon: "diff", onSelect: () => onCompare(older, version) },
            { type: "separator" },
            onNameVersion && { id: "name", label: version.name ? t.version.rename : t.version.name, icon: "flag", onSelect: () => setNaming(version.id) },
            onDuplicate && { id: "duplicate", label: t.version.duplicate, icon: "copy", onSelect: () => act.run(() => onDuplicate(version)) },
            { type: "separator" },
            ...(menuFor?.(version) ?? []),
          ];
          return (
            <li key={version.id} data-on={on || undefined} data-latest={isLatest || undefined}>
              <div className="du-artifacts-history-line">
                {naming === version.id && onNameVersion
                  ? <EditableTitle as="span" value={version.name ?? ""} label={t.version.name} maxLength={40} editing onEditingChange={(open) => { if (!open) setNaming(undefined); }} onRename={(name) => onNameVersion(version, name)} />
                  : (
                    <button type="button" className="du-artifacts-history-open" aria-current={on ? "true" : undefined} onClick={() => onChange(version.id)}>
                      {version.name ?? t.version.number(number)}
                      {version.name && <span>{t.version.number(number)}</span>}
                    </button>
                  )}
                {isLatest && <Badge size="sm">{t.version.latest}</Badge>}
                {version.published && <Badge size="sm" tone="success">{t.version.published}</Badge>}
                <span className="du-artifacts-history-menu">
                  <Menu label={t.common.actionsOf(t.version.number(number))} entries={entries} align="end" trigger={<IconButton icon="more" label={t.common.moreActions} size="xs" />} />
                </span>
              </div>
              {(version.summary || from) && <p>{from ? t.version.restoredFrom(versionNumber(versions, from)) : version.summary}</p>}
              {version.request && <blockquote>{version.request}</blockquote>}
              {version.problem && <p className="du-artifacts-history-problem"><Icon name="alert" size="sm" />{version.problem}</p>}
              <div className="du-artifacts-history-meta">
                {version.by && <Byline actor={version.by} size="xs" />}
                {version.at !== undefined && <Timestamp at={version.at} />}
                {version.changes && <ChangeCount {...version.changes} />}
              </div>
            </li>
          );
        })}
      </ol>
      {onLoadMore && <Button size="sm" variant="ghost" block busy={more.busy} onClick={() => void more.run()}>{more.problem ?? t.version.earlier}</Button>}
    </div>
  );
}

/** 增减行数。颜色之外还有正负号。 */
export function ChangeCount({ added, removed }: { added: number; removed: number }) {
  const t = useArtifactWords();
  return (
    <span className="du-artifacts-changes" role="img" aria-label={t.version.changes(added, removed)}>
      <span>+{added}</span><span>−{removed}</span>
    </span>
  );
}
