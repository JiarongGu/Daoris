import { useMergedRef } from "../../foundation/hooks.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { ResizeEdge } from "../../navigation/layout/ResizeEdge.tsx";
import { useFileWords } from "../../files/words.ts";
import { InlineEdit } from "../../forms/inputs/Inline.tsx";
import { useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { useAct } from "../core/act.ts";
import { findVersion } from "../core/format.ts";
import { Button, cx, Icon, IconButton, isComposing, useControlled, useCopy, useElementSize, announce, type IconSource } from "../core/foundation.ts";
import { revealWithin } from "../core/reveal.ts";
import type { Artifact, ArtifactSummary, ArtifactVersion } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import { KindMark, useKind } from "./KindMark.tsx";
import { VersionHistory } from "../../files/VersionHistory.tsx";
import { VersionNotice, VersionStepper } from "./Versions.tsx";
import { Menu, type MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { Segments, type SegmentOption } from "../../foundation/Segments.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import "./workbench.css";

/** 交给每个渲染函数的现场。 */
export interface WorkbenchContext {
  artifact: Artifact;
  version: ArtifactVersion | undefined;
  /** 第几版。 */
  number: number;
  latest: boolean;
  /** 每次重新载入加一，可以当 key 用。 */
  reloads: number;
  /** 工作台此刻的宽窄。 */
  width: "narrow" | "medium" | "wide";
}

export interface WorkbenchView {
  id: string;
  label: string;
  icon: IconSource;
  render: (context: WorkbenchContext) => ReactNode;
  disabled?: boolean;
  count?: number;
}

export interface WorkbenchSide {
  id: string;
  label: string;
  icon: IconSource;
  count?: number;
  render: (context: WorkbenchContext) => ReactNode;
  /** 固定在底部、不随内容滚动的一块，例如批量动作。 */
  footer?: ReactNode;
}

export interface ArtifactWorkbenchProps extends RootProps<HTMLElement> {
  artifact: Artifact;
  /** 几种看法，通常是预览和源代码。切走再切回来，原来的滚动和状态都在。 */
  views: readonly WorkbenchView[];
  view?: string | undefined;
  defaultView?: string | undefined;
  onViewChange?: ((view: string) => void) | undefined;

  /** 同一段对话里的其他产物，给了就能从标题处切换。 */
  artifacts?: readonly ArtifactSummary[] | undefined;
  onSelectArtifact?: ((id: string) => void) | undefined;

  /** 正在看的版本。null 是“跟着最新的走”；不给就由工作台自己管。 */
  versionId?: string | null | undefined;
  defaultVersionId?: string | undefined;
  /** 选了最新一版时给 null，以后有新版本会自动跟上。 */
  onVersionChange?: ((id: string | null) => void) | undefined;
  onRestore?: ((version: ArtifactVersion) => unknown) | undefined;
  onCompare?: ((from: ArtifactVersion, to: ArtifactVersion) => void) | undefined;
  onNameVersion?: ((version: ArtifactVersion, name: string) => unknown) | undefined;

  /** 侧边的几块：批注、微调、数据……版本历史会自动排在最前。 */
  sides?: readonly WorkbenchSide[] | undefined;
  side?: string | null | undefined;
  onSideChange?: ((side: string | null) => void) | undefined;

  onRename?: ((title: string) => unknown) | undefined;
  /** 复制按钮要复制的内容。 */
  copyText?: string | ((context: WorkbenchContext) => string | Promise<string>) | undefined;
  /** 复制旁边的下拉：另存、导出各种格式。 */
  copyMenu?: MenuEntryList | undefined;
  onRefresh?: (() => unknown) | undefined;
  onShare?: (() => unknown) | undefined;
  /** 已经在对外分享，按钮上有一个小点。 */
  shared?: boolean | undefined;
  /** “更多”里的动作。窄的时候，放不下的按钮也会收进这里。 */
  menu?: MenuEntryList | undefined;
  /** 头部里另外的工具，例如设备尺寸。 */
  tools?: ReactNode;

  expanded?: boolean | undefined;
  onExpandedChange?: ((expanded: boolean) => void) | undefined;
  onClose?: (() => void) | undefined;

  /** 盖住内容区的一层，例如比较。给了它就不显示各个看法。 */
  cover?: ReactNode;
  /** 浮在内容上的东西：问题提示、选区工具条、批注。 */
  overlay?: ReactNode;
  /** 贴在底部的一条，通常是修改请求的输入框。 */
  footer?: ReactNode;
}

/**
 * 产物工作台：头部、内容、侧栏、底栏。
 * 内容怎么画由 views 决定，工作台只管切换、版本、宽窄和键盘。
 */
export function ArtifactWorkbench({
  artifact, views, view, defaultView, onViewChange, artifacts, onSelectArtifact, versionId, defaultVersionId, onVersionChange,
  onRestore, onCompare, onNameVersion, sides = [], side, onSideChange, onRename, copyText, copyMenu = [], onRefresh, onShare, shared,
  menu = [], tools, expanded, onExpandedChange, onClose, cover, overlay, footer, className, style, ref,
}: ArtifactWorkbenchProps) {
  const t = useArtifactWords(), v = useFileWords();
  const look = useKind(artifact.kind);
  const root = useRef<HTMLElement>(null);
  const outer = useMergedRef(root, ref);
  const size = useElementSize(root);
  const width: WorkbenchContext["width"] = size === undefined || size.width >= 760 ? "wide" : size.width >= 620 ? "medium" : "narrow";
  const wide = width === "wide";
  const narrow = width === "narrow";
  const id = useId();

  const [viewId, setView] = useControlled(view, defaultView ?? views[0]?.id ?? "", onViewChange);
  const [ownVersion, setOwnVersion] = useState<string | null>(defaultVersionId ?? null);
  const chosenVersion = versionId === undefined ? ownVersion : versionId;
  const spot = findVersion(artifact.versions, chosenVersion ?? undefined);
  const [ownSide, setOwnSide] = useState<string | null>(null);
  const sideId = side === undefined ? ownSide : side;
  const [ownExpanded, setOwnExpanded] = useState(false);
  const full = expanded ?? ownExpanded;
  const [sideWidth, setSideWidth] = useState(300);
  const [reloads, setReloads] = useState(0);
  const [renaming, setRenaming] = useState(false);
  const act = useAct((work: () => unknown) => work());
  const { state: copied, copy } = useCopy();

  const showVersion = (next: string | null) => {
    const target = next === artifact.versions[artifact.versions.length - 1]?.id ? null : next;
    setOwnVersion(target);
    onVersionChange?.(target);
  };
  const showSide = (next: string | null) => { setOwnSide(next); onSideChange?.(next); };
  const setFull = (next: boolean) => { setOwnExpanded(next); onExpandedChange?.(next); };
  const context: WorkbenchContext = { artifact, version: spot.version, number: spot.number, latest: spot.latest, reloads, width };

  const history: WorkbenchSide[] = artifact.versions.length > 1 ? [{
    id: "history", label: v.version.title, icon: "history",
    render: () => <VersionHistory versions={artifact.versions} value={spot.version?.id} onChange={showVersion} onRestore={onRestore} onCompare={onCompare} onNameVersion={onNameVersion} />,
  }] : [];
  const allSides = [...history, ...sides];
  const openSide = allSides.find((item) => item.id === sideId);
  const current = views.find((item) => item.id === viewId) ?? views[0];

  // 看过的都留着，只是藏起来；换了产物或版本就从头来。
  const scope = `${artifact.id}/${spot.version?.id ?? ""}`;
  const [seen, setSeen] = useState<{ scope: string; views: string[] }>({ scope, views: [] });
  const live = seen.scope === scope ? seen.views : [];
  const currentId = current?.id;
  useEffect(() => {
    if (!currentId) return;
    setSeen((old) => old.scope !== scope ? { scope, views: [currentId] } : old.views.includes(currentId) ? old : { scope, views: [...old.views, currentId] });
  }, [scope, currentId]);

  const refresh = () => { setReloads((old) => old + 1); if (onRefresh) void act.run(onRefresh); };
  const takeCopy = async () => {
    if (copyText === undefined) return;
    const done = await copy(typeof copyText === "string" ? copyText : () => copyText(context));
    announce(done ? t.common.copied : t.common.copyFailed, done ? "polite" : "assertive");
  };
  const share = () => { if (onShare) void act.run(onShare); };

  const options: SegmentOption[] = views.map((item, index) => ({ value: item.id, label: item.label, icon: item.icon, disabled: item.disabled, count: item.count, shortcut: `alt+${index + 1}` }));
  const switcher: MenuEntryList = (artifacts ?? []).map((item) => ({
    id: item.id, label: item.title, checked: item.id === artifact.id, onSelect: () => { if (item.id !== artifact.id) onSelectArtifact?.(item.id); },
  }));
  const more: MenuEntryList = [
    ...(narrow ? [
      copyText !== undefined && { id: "copy", label: t.workbench.copy, icon: "copy" as const, onSelect: takeCopy },
      ...copyMenu,
      { type: "separator" as const },
    ] : []),
    !wide && { id: "refresh", label: t.workbench.refresh, icon: "refresh", onSelect: refresh },
    !wide && { id: "expand", label: full ? t.workbench.shrink : t.workbench.expand, icon: full ? "shrink" : "expand", onSelect: () => setFull(!full) },
    ...(wide ? [] : allSides.map((item) => ({ id: `side-${item.id}`, label: item.label, icon: item.icon, checked: item.id === sideId, onSelect: () => showSide(item.id === sideId ? null : item.id) }))),
    { type: "separator" },
    onRename && { id: "rename", label: t.common.rename, icon: "edit", onSelect: () => setRenaming(true) },
    ...menu,
  ];

  const onKeyDown = (event: KeyboardEvent) => {
    if (event.defaultPrevented || isComposing(event)) return;
    if (event.key === "Escape" && full) { event.preventDefault(); setFull(false); return; }
    if (!event.altKey || event.ctrlKey || event.metaKey) return;
    // 苹果键盘上按住 Option 会打出别的字，所以认键位不认字。
    const digit = /^Digit([1-9])$/u.exec(event.code)?.[1];
    const target = digit ? views[Number(digit) - 1] : undefined;
    if (target && !target.disabled) setView(target.id);
    else if (event.code === "Comma" && spot.previous) showVersion(spot.previous.id);
    else if (event.code === "Period" && spot.next) showVersion(spot.next.id);
    else return;
    event.preventDefault();
  };

  const segments = views.length > 1 && !cover && current && <Segments size="sm" as="tabs" label={t.workbench.views} iconOnly={!wide} value={current.id} options={options} onChange={setView} panelId={`${id}-body`} />;
  const stepper = !cover && <VersionStepper versions={artifact.versions} value={spot.version?.id} onChange={showVersion} onOpenHistory={() => showSide("history")} />;

  return (
    <section style={style} ref={outer} aria-label={t.workbench.label(artifact.title)} data-width={width} data-full={full || undefined} className={cx("du-artifacts-workbench", className)} onKeyDown={onKeyDown}>
      <header className="du-artifacts-workbench-head">
        <div className="du-artifacts-workbench-name">
          <KindMark kind={artifact.kind} size="sm" />
          <div>
            <h2 className="du-artifacts-title" title={artifact.title}>{onRename ? <InlineEdit value={artifact.title} label={t.common.rename} onCommit={onRename} editing={renaming} onEditingChange={setRenaming} /> : artifact.title}</h2>
            {!narrow && <small>{[look.label, artifact.format].filter(Boolean).join(" · ")}{artifact.updatedAt !== undefined && wide && <> · <Timestamp at={artifact.updatedAt} /></>}</small>}
          </div>
          {switcher.length > 1 && onSelectArtifact && <Menu label={t.workbench.others} entries={switcher} trigger={<IconButton icon="chevronUpDown" label={t.workbench.others} size="xs" />} />}
        </div>
        {!narrow && segments}
        {!narrow && stepper}
        {wide && tools}
        <div className="du-artifacts-workbench-acts">
          {wide && allSides.map((item) => (
            <IconButton key={item.id} icon={item.icon} label={item.label} size="sm" pressed={item.id === sideId} badge={item.count ?? false} onClick={() => showSide(item.id === sideId ? null : item.id)} />
          ))}
          {wide && <IconButton icon="refresh" label={t.workbench.refresh} size="sm" busy={act.busy} onClick={refresh} />}
          {!narrow && copyText !== undefined && (
            <span className="du-artifacts-split">
              <Button size="sm" icon={copied === "copied" ? "check" : copied === "failed" ? "alert" : "copy"} onClick={() => void takeCopy()}>{copied === "copied" ? t.common.copied : copied === "failed" ? t.common.copyFailed : t.common.copy}</Button>
              <Menu label={t.workbench.copyMore} entries={copyMenu} align="end" trigger={<IconButton icon="chevronDown" variant="outline" label={t.workbench.copyMore} size="sm" />} />
            </span>
          )}
          {onShare && (narrow
            ? <IconButton icon="share" label={t.workbench.share} size="sm" badge={shared ?? false} onClick={share} />
            : <Button size="sm" variant="solid" tone="neutral" icon={shared ? "globe" : "share"} onClick={share}>{shared ? t.workbench.shared : t.workbench.share}</Button>)}
          <Menu label={t.common.moreActions} entries={more} align="end" trigger={<IconButton icon="more" label={t.common.moreActions} size="sm" />} />
          {wide && <IconButton icon={full ? "shrink" : "expand"} label={full ? t.workbench.shrink : t.workbench.expand} size="sm" onClick={() => setFull(!full)} />}
          {onClose && <IconButton icon="close" label={t.workbench.close} size="sm" onClick={onClose} />}
        </div>
      </header>
      {narrow && (segments || (stepper && artifact.versions.length > 1)) && <div className="du-artifacts-workbench-second">{segments}{stepper}</div>}
      {!wide && tools && !cover && <div className="du-artifacts-workbench-second">{tools}</div>}
      {act.error && <Callout size="sm" tone="danger" className="du-artifacts-workbench-strip" onDismiss={act.clear}>{act.error}</Callout>}
      {!cover && <VersionNotice versions={artifact.versions} value={spot.version?.id} onLatest={() => showVersion(null)} onRestore={onRestore}
        onCompare={onCompare && (() => { const latest = artifact.versions[artifact.versions.length - 1]; if (spot.version && latest) onCompare(spot.version, latest); })} />}

      <div className="du-artifacts-workbench-body">
        <div id={`${id}-body`} {...(views.length > 1 && !cover ? { role: "tabpanel", "aria-label": current?.label } : {})} className="du-artifacts-workbench-main">
          {cover}
          {views.filter((item) => item === current || live.includes(item.id)).map((item) => (
            <div key={`${scope}/${item.id}`} className="du-artifacts-workbench-view" hidden={item !== current || Boolean(cover)}>{item.render(context)}</div>
          ))}
          {!cover && overlay}
        </div>
        {openSide && (
          <>
            {wide && <ResizeEdge line label={t.workbench.resizeSide} upright way={-1} value={sideWidth} min={240} max={Math.max(280, Math.min(560, (size?.width ?? 900) - 360))} onReset={() => setSideWidth(300)} onChange={setSideWidth} />}
            <aside aria-label={openSide.label} className="du-artifacts-workbench-side" style={wide ? { width: sideWidth } : undefined}
              onKeyDown={(event) => { if (event.key === "Escape" && !event.defaultPrevented && !isComposing(event)) { event.preventDefault(); showSide(null); } }}>
              <header>
                <strong>{openSide.label}</strong>
                <IconButton icon="close" label={t.workbench.closeSide} size="xs" onClick={() => showSide(null)} />
              </header>
              <div>{openSide.render(context)}</div>
              {openSide.footer && <footer>{openSide.footer}</footer>}
            </aside>
          </>
        )}
      </div>
      {footer && !cover && <footer className="du-artifacts-workbench-foot">{footer}</footer>}
    </section>
  );
}

export interface ArtifactTabsProps extends RootProps {
  artifacts: readonly ArtifactSummary[];
  value: string;
  onChange: (id: string) => void;
  onClose?: ((id: string) => void) | undefined;
}

/** 同时开着几个产物时的标签条。Delete 关掉当前的，中键也行。 */
export function ArtifactTabs({ artifacts, value, onChange, onClose, className, style, ref }: ArtifactTabsProps) {
  const t = useArtifactWords(), v = useFileWords();
  const row = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(row, ref);
  useEffect(() => { revealWithin(row.current, row.current?.querySelector("[aria-selected=true]")); }, [value]);
  const focusAt = (index: number) => row.current?.querySelectorAll<HTMLElement>("[role=tab]")[index]?.focus();
  return (
    <div style={style} ref={outer} role="tablist" aria-label={t.workbench.open} className={cx("du-artifacts-tabs", className)}>
      {artifacts.map((artifact, index) => {
        const on = artifact.id === value;
        return (
          <div key={artifact.id} role="presentation" data-on={on || undefined} onAuxClick={(event) => { if (event.button === 1 && onClose) { event.preventDefault(); onClose(artifact.id); } }}>
            <button type="button" role="tab" aria-selected={on} tabIndex={on ? 0 : -1} title={artifact.title} onClick={() => onChange(artifact.id)}
              onKeyDown={(event) => {
                const step = event.key === "ArrowRight" ? 1 : event.key === "ArrowLeft" ? -1 : 0;
                const next = event.key === "Home" ? 0 : event.key === "End" ? artifacts.length - 1 : (index + step + artifacts.length) % artifacts.length;
                if (event.key === "Delete" && onClose) { event.preventDefault(); onClose(artifact.id); return; }
                if (!step && event.key !== "Home" && event.key !== "End") return;
                event.preventDefault();
                const target = artifacts[next];
                if (target) { onChange(target.id); focusAt(next); }
              }}>
              {artifact.status === "generating" ? <span className="du-artifacts-tabs-dot" /> : artifact.status === "failed" ? <Icon name="alert" size="sm" /> : <KindMark kind={artifact.kind} size="xs" />}
              <span>{artifact.title}</span>
            </button>
            {onClose && <IconButton icon="close" label={t.workbench.closeTab(artifact.title)} size="xs" tabIndex={-1} hint={false} onClick={() => onClose(artifact.id)} />}
          </div>
        );
      })}
    </div>
  );
}
