import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useAct } from "../core/act.ts";
import { findVersion } from "../core/format.ts";
import { useFileWords } from "../../files/words.ts";
import { versionNumber } from "../../files/VersionHistory.tsx";
import { Button, IconButton } from "../core/foundation.ts";
import type { ArtifactVersion } from "../types.ts";
import { Menu, type MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import "./versions.css";

export interface VersionStepperProps extends RootProps {
  versions: readonly ArtifactVersion[];
  /** 正在看的版本。不给就是最新的。 */
  value?: string | undefined;
  onChange: (id: string) => void;
  /** 菜单底部多一项“版本历史”。 */
  onOpenHistory?: (() => void) | undefined;
  size?: "xs" | "sm" | undefined;
}

/** 前一版、后一版，中间点开能直接跳到任何一版。只有一版时不出现。 */
export function VersionStepper({ versions, value, onChange, onOpenHistory, size = "sm", className, style, ref }: VersionStepperProps) {
  const t = useFileWords();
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
    <div style={style} ref={ref} role="group" aria-label={t.version.title} className={cx("du-artifacts-stepper", className)}>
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

export interface VersionNoticeProps extends RootProps {
  versions: readonly ArtifactVersion[];
  value: string | undefined;
  onLatest: () => void;
  onRestore?: ((version: ArtifactVersion) => unknown) | undefined;
  onCompare?: (() => void) | undefined;
}

/** 正在看旧版本时，贴在内容上方的一条。恢复是新建一版，不会丢东西，所以不再追问。 */
export function VersionNotice({ versions, value, onLatest, onRestore, onCompare, className, style, ref }: VersionNoticeProps) {
  const t = useFileWords();
  const act = useAct(onRestore);
  const spot = findVersion(versions, value);
  const { version } = spot;
  if (!version || spot.latest) return null;
  return (
    <Callout ref={ref} style={style} size="sm" tone={act.error ? "danger" : "info"} icon="history" className={cx("du-artifacts-version-notice", className)} actions={<>
      {onCompare && <Button size="xs" variant="ghost" onClick={onCompare}>{t.version.compareLatest}</Button>}
      {onRestore && <Button size="xs" hint={t.version.restoreHint} busy={act.busy} onClick={() => void act.run(version)}>{t.version.restore}</Button>}
      <Button size="xs" variant="solid" tone="neutral" onClick={onLatest}>{t.version.toLatest}</Button>
    </>}>
      {act.error ?? t.version.viewingOld(spot.number, versionNumber(versions, versions[versions.length - 1] ?? version))}
    </Callout>
  );
}

