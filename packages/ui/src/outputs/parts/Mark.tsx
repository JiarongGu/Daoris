// 认出一项产出靠的两样东西：缩略图和状态记号。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { isValidElement, useState } from "react";
import { Icon, type IconName, type IconSize } from "../../foundation/Icon.tsx";
import { inferKind } from "../../files/format.ts";
import type { FileKind } from "../../files/types.ts";
import { StateMark } from "../../foundation/Status.tsx";
import { workState } from "../core/gather.ts";
import type { OutputItem, OutputKind } from "../types.ts";
import { useWords } from "../words.ts";
import "../styles/parts.css";

export const outputIcon: Record<OutputKind, IconName> = {
  command: "terminal", task: "layers", tool: "tool", change: "diff", document: "fileText", report: "book", sheet: "table", slides: "monitor", image: "image", page: "globe", artifact: "box", file: "file",
};

const kindIcon: Record<FileKind, IconName> = {
  folder: "folderOpen", image: "image", video: "video", audio: "music", document: "fileText", pdf: "book", sheet: "table", slides: "monitor", text: "fileText", code: "fileCode", design: "palette", model: "box", font: "text", archive: "archive", other: "file",
};
/** 一个文件名该配哪个图标。 */
export const fileIcon = (name: string): IconName => kindIcon[inferKind(name)];
/** 一项产出该配哪个图标。只说是文件的，按名字再认一认。 */
export const iconOf = ({ kind, title }: OutputItem): IconName => kind === "file" ? fileIcon(title) : outputIcon[kind];

export interface OutputMarkProps extends RootProps<HTMLSpanElement> {
  item: OutputItem;
  size?: IconSize;
  /** 把状态写出来；默认只画记号，说法给读屏。 */
  label?: boolean;
}

/** 状态记号。形状各不相同，不靠颜色也分得清。 */
export function OutputMark({ item, size = "sm", label, className, style, ref }: OutputMarkProps) {
  const words = useWords();
  return <StateMark ref={ref} style={style} state={workState[item.state]} label={words.states[item.state]} iconOnly={!label} size={size} className={cx("du-outputs-mark", className)} />;
}

export interface OutputThumbProps extends Pick<RootProps, "className" | "style"> {
  item: OutputItem;
  /** 代替这一类的图标。 */
  icon?: IconName;
  size?: IconSize;
}

/** 有画面的给一小张画面，别的给这一类的图标。只给眼睛看。 */
export function OutputThumb({ item, icon = iconOf(item), size = "md", className, style }: OutputThumbProps) {
  const { thumbnail, content } = item;
  const [broken, setBroken] = useState<string>();
  const src = typeof thumbnail === "string" ? thumbnail : thumbnail === undefined && content?.type === "image" ? content.src : undefined;
  const picture = src && broken !== src ? <img src={src} alt="" loading="lazy" draggable={false} onError={() => setBroken(src)} /> : isValidElement(thumbnail) && thumbnail;
  return picture ? <span style={style} aria-hidden="true" className={cx("du-outputs-thumb", className)}>{picture}</span> : <Icon className={className} style={style} name={icon} size={size} />;
}
