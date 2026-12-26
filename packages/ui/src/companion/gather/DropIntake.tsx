import type { RootProps } from "../../foundation/utils.ts";
import type { ReactNode } from "react";
import { cx, Icon, InlineMessage, renderIcon, Spinner, useActing, useDropRegion, useRoving, type IconName } from "../base.ts";
import { beginAppDrag, glanceDrop, readDrop } from "../core/drop.ts";
import { sourceName } from "../core/material.ts";
import type { DropKind, DroppedStuff, Handled, IncomingDrag, SourceApp } from "../types.ts";
import { AppMark } from "../window/AppMark.tsx";
import { useCompanionWords } from "../words.tsx";
import "./drop.css";

const icons: Record<DropKind, IconName> = { app: "layers", window: "monitor", files: "file", text: "text", link: "globe" };
const everything: readonly DropKind[] = ["app", "window", "files", "text", "link"];

export interface DropIntakeProps extends RootProps {
  /** 宿主看到的系统拖动。从任务栏、窗口标题拖来的东西网页收不到，由宿主报告在上面、离开时给 null。 */
  incoming?: IncomingDrag | null;
  /** 网页自己收到的：文件、文字、网址，以及从 AppShelf 拖来的应用。 */
  onDropped: (stuff: DroppedStuff) => Handled;
  accepts?: readonly DropKind[];
  /** 途中就能判断的拒收，返回给人看的原因。 */
  refuse?: (drag: IncomingDrag) => string | undefined;
  /** cover 包住内容，拖着东西时才出现；panel 平时就是一块虚线框。 */
  variant?: "cover" | "panel";
  title?: ReactNode;
  description?: ReactNode;
  children?: ReactNode;
}

/** 接住从桌面拖来的应用、窗口、文件、文字和网页。途中就说收不收，松手之后才处理。 */
export function DropIntake({ incoming, onDropped, accepts = everything, refuse, variant = "cover", title, description, children, className, style, ref }: DropIntakeProps) {
  const words = useCompanionWords();
  const acting = useActing(words.failed);
  const judge = (glance: IncomingDrag): IncomingDrag => {
    const why = accepts.includes(glance.kind) ? refuse?.(glance) : words.drop.refused;
    return why ? { ...glance, refused: why } : glance;
  };
  const region = useDropRegion<IncomingDrag>({
    // 里面的编辑器已经收下的文字不再收一次。
    glance: (event) => {
      const glance = event.defaultPrevented ? undefined : glanceDrop(event.dataTransfer);
      return glance ? judge(glance) : null;
    },
    onDrop: (data, { refused }) => {
      if (refused) return;
      const stuff = readDrop(data);
      if (stuff.apps.length + stuff.files.length + stuff.folders.length === 0 && !stuff.text && !stuff.link) return;
      void acting.run("drop", () => onDropped(stuff));
    },
    effect: ({ kind, refused }) => (refused || acting.busy ? "none" : kind === "app" || kind === "link" ? "link" : "copy"),
  });
  const drag = incoming ?? region.over;

  const what = drag && (drag.name ? `“${drag.name}”` : drag.kind === "files" && drag.count ? words.drop.count(drag.count) : words.drop.what[drag.kind]);
  const say = drag && (drag.refused ?? words.drop.over(what!));
  const face = (
    <>
      <span className="du-companion-drop-icon">{acting.busy ? <Spinner size="xl" /> : drag ? renderIcon(drag.refused ? "ban" : drag.icon ?? icons[drag.kind], "xl") : <Icon name="download" size="xl" />}</span>
      <b>{say || (title ?? words.drop.title)}</b>
      {!drag && <span>{description ?? words.drop.hint}</span>}
    </>
  );
  return (
    <div style={style} ref={ref} data-variant={variant} data-over={drag ? (drag.refused ? "refused" : "ok") : undefined} className={cx("du-companion-drop", className)} {...region.props}>
      {variant === "panel" && <div className="du-companion-drop-panel">{face}</div>}
      {children}
      {variant === "cover" && (drag || acting.busy) && <div className="du-companion-drop-cover">{face}</div>}
      <span role="status" className="du-foundation-hidden">{say || ""}</span>
      {acting.error && <InlineMessage tone="danger" className="du-companion-drop-problem">{acting.error}</InlineMessage>}
    </div>
  );
}

export interface AppShelfProps extends RootProps {
  apps: readonly SourceApp[];
  /** 按下就连上，和拖过去是同一件事。键盘和触摸屏走这条路。 */
  onSelect: (app: SourceApp) => void;
  /** 已经连着的应用编号。 */
  linked?: readonly string[];
}

/** 打开着的应用，可以拖到小窗上，也可以直接按。 */
export function AppShelf({ apps, onSelect, linked = [], className, style, ref }: AppShelfProps) {
  const words = useCompanionWords();
  const move = useRoving({ selector: "button" });
  return (
    <div style={style} ref={ref} role="toolbar" aria-label={words.drop.apps} title={words.drop.appKeys} className={cx("du-companion-shelf", className)} onKeyDown={move}>
      {apps.map((app) => {
        const on = linked.includes(app.id);
        return (
          <button key={app.id} type="button" draggable={app.state !== "gone"} aria-pressed={on} disabled={app.state === "gone"} title={sourceName(app)} aria-label={[sourceName(app), on && words.drop.linked].filter(Boolean).join("，")}
            onDragStart={(event) => beginAppDrag(event.dataTransfer, app)} onClick={() => onSelect(app)}>
            <AppMark app={app} size="md" /><span>{app.name}</span>
          </button>
        );
      })}
    </div>
  );
}
