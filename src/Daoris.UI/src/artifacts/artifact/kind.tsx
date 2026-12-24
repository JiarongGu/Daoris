import { cx, renderIcon, type IconSource } from "../core/foundation.ts";
import type { ArtifactKind, KindLook } from "../types.ts";
import { useArtifactSettings } from "../words.tsx";

const icons: Record<string, IconSource> = {
  document: "fileText", code: "fileCode", page: "globe", app: "box", image: "image", diagram: "branch",
  slides: "monitor", sheet: "table", data: "database", audio: "speaker", video: "play",
};

/** 一种产物的图标和叫法。应用在 ArtifactsProvider 里登记过的优先。 */
export function useKind(kind: ArtifactKind): KindLook {
  const { kinds, words } = useArtifactSettings();
  const known = words.kinds as Record<string, string>;
  return kinds[kind] ?? { label: known[kind] ?? kind, icon: icons[kind] ?? "file" };
}

/** 种类的小方块，用在列表、标签和没有缩略图的地方。 */
export function KindMark({ kind, size = 28, className }: { kind: ArtifactKind; size?: number; className?: string }) {
  const look = useKind(kind);
  return (
    <span aria-hidden="true" className={cx("du-artifacts-kind", className)} style={{ width: size, height: size, borderRadius: Math.round(size * 0.28) }}>
      {renderIcon(look.icon, Math.round(size * 0.58))}
    </span>
  );
}
