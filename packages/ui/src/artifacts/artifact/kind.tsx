import type { RootProps } from "../../foundation/utils.ts";
import { Avatar, type AvatarSize } from "../../foundation/avatar.tsx";
import type { IconSource } from "../core/foundation.ts";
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
export function KindMark({ kind, size = "md", className, style, ref }: { kind: ArtifactKind; size?: AvatarSize } & RootProps<HTMLSpanElement>) {
  const look = useKind(kind);
  return <Avatar ref={ref} style={style} decorative shape="square" hue="neutral" name={look.label} icon={look.icon} size={size} className={className} />;
}
