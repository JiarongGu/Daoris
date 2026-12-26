import { useMergedRef } from "../../foundation/hooks.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useId, useRef, useState, type CSSProperties, type KeyboardEvent, type ReactNode } from "react";
import { hostOf } from "../core/format.ts";
import { CopyButton, cx, Icon, IconButton, isComposing, renderIcon, Spinner, useControlled, useElementSize, type IconSource } from "../core/foundation.ts";
import { revealWithin } from "../core/reveal.ts";
import { useArtifactWords } from "../words.tsx";
import { useContextMenu } from "../../navigation/overlay/MenuButton.tsx";
import { Menu, type MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { ProgressBar } from "../../foundation/Loading.tsx";
import "./browser.css";

/* ---------- 标签 ---------- */

export interface BrowserTab {
  id: string;
  title: string;
  address: string;
  icon?: IconSource;
  loading?: boolean;
  /** 助手正在这个标签里操作。 */
  controlled?: boolean;
  /** 在等用户确认一件事。 */
  waiting?: boolean;
  pinned?: boolean;
}

export interface BrowserTabsProps extends RootProps {
  tabs: readonly BrowserTab[];
  value: string;
  onChange: (id: string) => void;
  onClose?: ((id: string) => void) | undefined;
  onAdd?: (() => void) | undefined;
  menuFor?: ((tab: BrowserTab) => MenuEntryList) | undefined;
}

/** 浏览器的标签条。助手在用的标签有一圈主色，等你确认的有一个点。 */
export function BrowserTabs({ tabs, value, onChange, onClose, onAdd, menuFor, className, style, ref }: BrowserTabsProps) {
  const t = useArtifactWords();
  const row = useRef<HTMLDivElement>(null);
  useEffect(() => { revealWithin(row.current, row.current?.querySelector("[aria-selected=true]")); }, [value, tabs.length]);
  const step = (event: KeyboardEvent, index: number) => {
    const to = { ArrowRight: index + 1, ArrowLeft: index - 1, Home: 0, End: tabs.length - 1 }[event.key];
    if (event.key === "Delete" && onClose) { event.preventDefault(); onClose(tabs[index]?.id ?? ""); return; }
    if (to === undefined) return;
    event.preventDefault();
    const at = (to + tabs.length) % tabs.length;
    const tab = tabs[at];
    if (tab) onChange(tab.id);
    row.current?.querySelectorAll<HTMLElement>("[role=tab]")[at]?.focus();
  };
  return (
    <div style={style} ref={ref} className={cx("du-artifacts-browser-tabs", className)}>
      <div ref={row} role="tablist" aria-label={t.browser.tabs}>
        {tabs.map((tab, index) => <TabItem key={tab.id} tab={tab} on={tab.id === value} onSelect={() => onChange(tab.id)} onClose={onClose && (() => onClose(tab.id))} entries={menuFor?.(tab) ?? []} onKeyDown={(event) => step(event, index)} />)}
      </div>
      {onAdd && <IconButton icon="plus" label={t.browser.newTab} size="xs" onClick={onAdd} />}
    </div>
  );
}

function TabItem({ tab, on, entries, onSelect, onClose, onKeyDown }: { tab: BrowserTab; on: boolean; entries: MenuEntryList; onSelect: () => void; onClose: (() => void) | undefined; onKeyDown: (event: KeyboardEvent) => void }) {
  const t = useArtifactWords();
  const context = useContextMenu(tab.title, () => entries);
  return (
    <div role="presentation" data-on={on || undefined} data-controlled={tab.controlled || undefined} data-pinned={tab.pinned || undefined} onContextMenu={context.onContextMenu} onAuxClick={(event) => { if (event.button === 1 && onClose) { event.preventDefault(); onClose(); } }}>
      <button type="button" role="tab" aria-selected={on} tabIndex={on ? 0 : -1} title={`${tab.title}\n${tab.address}`} onClick={onSelect} onKeyDown={onKeyDown}>
        {tab.loading ? <Spinner size="sm" /> : renderIcon(tab.icon ?? "globe", "sm")}
        <span>{tab.title || t.browser.untitled}</span>
        {tab.controlled && <span className="du-foundation-hidden">（{t.browser.controlled}）</span>}
        {tab.waiting && <i role="img" aria-label={t.browser.waiting} />}
      </button>
      {onClose && !tab.pinned && <IconButton icon="close" label={t.browser.closeTab(tab.title)} size="xs" hint={false} tabIndex={-1} onClick={onClose} />}
      {context.menu}
    </div>
  );
}

/* ---------- 地址栏 ---------- */

export interface AddressSuggestion {
  id: string;
  title: string;
  address: string;
  icon?: IconSource;
}

export interface AddressBarProps extends RootProps {
  address: string;
  onNavigate: (address: string) => void;
  loading?: boolean | undefined;
  /** 加载到几成，0 到 1。 */
  progress?: number | undefined;
  canGoBack?: boolean | undefined;
  canGoForward?: boolean | undefined;
  onBack?: (() => void) | undefined;
  onForward?: (() => void) | undefined;
  onReload?: (() => void) | undefined;
  onStop?: (() => void) | undefined;
  onHome?: (() => void) | undefined;
  /** local 是本机的页面，secure 是加密连接，insecure 是明文，blocked 是被策略拦下。 */
  security?: "local" | "secure" | "insecure" | "blocked" | undefined;
  /** 边输入边给的建议。 */
  suggestions?: readonly AddressSuggestion[] | undefined;
  onQueryChange?: ((query: string) => void) | undefined;
  onOpenExternal?: ((address: string) => void) | undefined;
  /** 右侧的工具：设备、点选、截图。 */
  tools?: ReactNode;
  /** 助手在用时不能改地址，写明原因。 */
  readOnlyReason?: string | undefined;
}

const securityIcons = { local: "monitor", secure: "lock", insecure: "unlock", blocked: "ban" } as const;

/** 前进后退、刷新、地址。平时只显示主要部分，点进去是完整地址。 */
export function AddressBar({ address, onNavigate, loading, progress, canGoBack, canGoForward, onBack, onForward, onReload, onStop, onHome, security, suggestions = [], onQueryChange, onOpenExternal, tools, readOnlyReason, className, style, ref }: AddressBarProps) {
  const t = useArtifactWords();
  const id = useId();
  const [draft, setDraft] = useState<string>();
  const [at, setAt] = useState(-1);
  const input = useRef<HTMLInputElement>(null);
  const editing = draft !== undefined;
  const open = editing && suggestions.length > 0;
  const leave = () => { setDraft(undefined); setAt(-1); };
  const go = (to: string) => { const next = to.trim(); leave(); input.current?.blur(); if (next) onNavigate(next); };
  const host = hostOf(address);
  const from = address.indexOf(host);

  return (
    <div style={style} ref={ref} className={cx("du-artifacts-address", className)}>
      <div>
        {onBack && <IconButton icon="arrowLeft" label={t.browser.back} size="sm" disabled={!canGoBack} onClick={onBack} />}
        {onForward && <IconButton icon="arrowRight" label={t.browser.forward} size="sm" disabled={!canGoForward} onClick={onForward} />}
        {loading && onStop ? <IconButton icon="close" label={t.browser.stop} size="sm" onClick={onStop} /> : onReload && <IconButton icon="refresh" label={t.browser.reload} size="sm" onClick={onReload} />}
        {onHome && <IconButton icon="home" label={t.browser.home} size="sm" onClick={onHome} />}
      </div>
      <div className="du-artifacts-address-box" data-security={security}>
        {security && <Icon name={securityIcons[security]} size="sm" label={t.browser.security[security]} />}
        {!editing && <button type="button" tabIndex={-1} aria-hidden="true" title={readOnlyReason ?? address} disabled={Boolean(readOnlyReason)} onClick={() => { setDraft(address); requestAnimationFrame(() => input.current?.select()); }}>
          {address ? <>{from >= 0 && address.slice(0, from).replace(/^https?:\/\//u, "")}<b>{host}</b>{from >= 0 && address.slice(from + host.length).replace(/^\/$/u, "")}</> : <span>{t.browser.placeholder}</span>}
        </button>}
        <input ref={input} role="combobox" aria-label={t.browser.address} aria-expanded={open} aria-controls={`${id}-list`} aria-autocomplete="list" {...(at >= 0 ? { "aria-activedescendant": `${id}-${at}` } : {})}
          value={draft ?? address} data-quiet={!editing || undefined} readOnly={Boolean(readOnlyReason)} spellCheck={false} autoComplete="off" autoCapitalize="off" inputMode="url"
          onFocus={(event) => { if (readOnlyReason) return; setDraft(address); const node = event.currentTarget; requestAnimationFrame(() => node.select()); }}
          onBlur={leave} onChange={(event) => { setDraft(event.target.value); setAt(-1); onQueryChange?.(event.target.value); }}
          onKeyDown={(event) => {
            if (isComposing(event)) return;
            if (event.key === "Enter") { event.preventDefault(); go(suggestions[at]?.address ?? draft ?? ""); }
            else if (event.key === "Escape") { event.preventDefault(); event.stopPropagation(); leave(); event.currentTarget.blur(); }
            else if (open && (event.key === "ArrowDown" || event.key === "ArrowUp")) { event.preventDefault(); const next = at + (event.key === "ArrowDown" ? 1 : -1); setAt(next < -1 ? suggestions.length - 1 : next >= suggestions.length ? -1 : next); }
          }} />
        {!editing && address && <CopyButton value={address} size="xs" label={t.browser.copyAddress} />}
        {!editing && address && onOpenExternal && <IconButton icon="external" label={t.browser.openExternal} size="xs" onClick={() => onOpenExternal(address)} />}
        {open && (
          <ul id={`${id}-list`} role="listbox" aria-label={t.browser.suggestions}>
            {suggestions.map((item, index) => (
              <li key={item.id} id={`${id}-${index}`} role="option" aria-selected={index === at} onPointerDown={(event) => event.preventDefault()} onPointerMove={() => setAt(index)} onClick={() => go(item.address)}>
                {renderIcon(item.icon ?? "history", "sm")}<span>{item.title}</span><small>{item.address}</small>
              </li>
            ))}
          </ul>
        )}
      </div>
      {tools && <div>{tools}</div>}
      {loading && <ProgressBar size="sm" max={1} className="du-artifacts-address-meter" label={t.browser.loading} value={progress} />}
    </div>
  );
}

/* ---------- 设备与画面大小 ---------- */

export interface DevicePreset {
  id: string;
  label: string;
  width: number;
  height: number;
  icon?: IconSource;
}

/** undefined 是铺满。 */
export interface ViewportSize {
  width: number;
  height: number;
  /** 选的是哪个设备；自己拖出来的没有。 */
  device?: string | undefined;
}

export const commonDevices: readonly DevicePreset[] = [
  { id: "phone", label: "390 × 844", width: 390, height: 844, icon: "chat" },
  { id: "tablet", label: "820 × 1180", width: 820, height: 1180, icon: "book" },
  { id: "laptop", label: "1280 × 800", width: 1280, height: 800, icon: "monitor" },
  { id: "desktop", label: "1440 × 900", width: 1440, height: 900, icon: "monitor" },
];

export interface DeviceBarProps extends RootProps {
  value: ViewportSize | undefined;
  onChange: (size: ViewportSize | undefined) => void;
  devices?: readonly DevicePreset[] | undefined;
  /** 1 是原大；fit 是缩到放得下。 */
  zoom?: number | "fit" | undefined;
  onZoomChange?: ((zoom: number | "fit") => void) | undefined;
  tools?: ReactNode;
}

/** 选设备、改宽高、转方向、缩放。 */
export function DeviceBar({ value, onChange, devices = commonDevices, zoom = "fit", onZoomChange, tools, className, style, ref }: DeviceBarProps) {
  const t = useArtifactWords();
  const names = t.browser.devices as Record<string, string>;
  const nameOf = (device: DevicePreset) => names[device.id] ?? device.label;
  const device = devices.find((item) => item.id === value?.device);
  return (
    <div style={style} ref={ref} role="group" aria-label={t.browser.viewport} className={cx("du-artifacts-device", className)}>
      <Menu label={t.browser.device} trigger={<button type="button" className="du-artifacts-device-name"><Icon name={value ? "monitor" : "expand"} size="sm" />{device ? nameOf(device) : value ? t.browser.custom : t.browser.fill}<Icon name="chevronDown" size="sm" /></button>}
        entries={[
          { id: "fill", label: t.browser.fill, icon: "expand", checked: value === undefined, onSelect: () => onChange(undefined) },
          { type: "separator" },
          ...devices.map((item) => ({ id: item.id, label: nameOf(item), description: `${item.width} × ${item.height}`, icon: item.icon ?? "monitor", checked: item.id === value?.device, onSelect: () => onChange({ width: item.width, height: item.height, device: item.id }) })),
        ]} />
      {value && (
        <>
          <SizeInput label={t.browser.width} value={value.width} onChange={(width) => onChange({ width, height: value.height })} />
          <span aria-hidden="true">×</span>
          <SizeInput label={t.browser.height} value={value.height} onChange={(height) => onChange({ width: value.width, height })} />
          <IconButton icon="refresh" label={t.browser.rotate} size="xs" onClick={() => onChange({ width: value.height, height: value.width, device: value.device })} />
        </>
      )}
      {value && onZoomChange && (
        <Menu label={t.browser.zoom} align="end" trigger={<button type="button" className="du-artifacts-device-name">{zoom === "fit" ? t.browser.zoomFit : `${Math.round(zoom * 100)}%`}<Icon name="chevronDown" size="sm" /></button>}
          entries={[{ id: "fit", label: t.browser.zoomFit, checked: zoom === "fit", onSelect: () => onZoomChange("fit") }, { type: "separator" }, ...[0.5, 0.75, 1, 1.25, 1.5].map((step) => ({ id: String(step), label: `${step * 100}%`, checked: zoom === step, onSelect: () => onZoomChange(step) }))]} />
      )}
      {tools && <span className="du-artifacts-device-tools">{tools}</span>}
    </div>
  );
}

const keepSize = (value: number) => Math.max(200, Math.min(3840, Math.round(value)));

function SizeInput({ label, value, onChange }: { label: string; value: number; onChange: (value: number) => void }) {
  const [text, setText] = useState<string>();
  const settle = () => { const next = Number(text); if (text && Number.isFinite(next)) onChange(keepSize(next)); setText(undefined); };
  return (
    <input inputMode="numeric" aria-label={label} value={text ?? value} className="du-artifacts-device-size" onFocus={(event) => event.currentTarget.select()} onChange={(event) => setText(event.target.value.replace(/\D/gu, ""))} onBlur={settle}
      onKeyDown={(event) => {
        if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); settle(); }
        const step = event.key === "ArrowUp" ? 1 : event.key === "ArrowDown" ? -1 : 0;
        if (step) { event.preventDefault(); setText(undefined); onChange(keepSize(value + step * (event.shiftKey ? 10 : 1))); }
      }} />
  );
}

export interface ViewportFrameProps extends RootProps {
  /** undefined 就铺满。 */
  size: ViewportSize | undefined;
  /** 给了它，边上会有把手，可以拖着改宽高。 */
  onSizeChange?: ((size: ViewportSize) => void) | undefined;
  zoom?: number | "fit" | undefined;
  /** 页面本身：PreviewFrame、外壳的内嵌浏览器，或一张截图。 */
  children: ReactNode;
  /** 跟着页面一起缩放位置的一层：批注、助手的指针。 */
  overlay?: ReactNode;
  /** 助手正在操作时，画面四周有一圈主色。 */
  controlled?: boolean | undefined;
}

/** 画面的容器：按设备大小摆放、缩放、拖边改尺寸。 */
export function ViewportFrame({ size, onSizeChange, zoom = "fit", children, overlay, controlled, className, style, ref }: ViewportFrameProps) {
  const t = useArtifactWords();
  const box = useRef<HTMLDivElement>(null);
  const room = useElementSize(box);
  const [dragging, setDragging] = useState(false);
  const from = useRef<{ x: number; y: number; width: number; height: number }>(undefined);
  const scale = !size || !room ? 1 : zoom === "fit" ? Math.min(1, room.width / size.width, room.height / size.height) : zoom;
  const outer: CSSProperties | undefined = size && { width: size.width * scale, height: size.height * scale };
  const inner: CSSProperties | undefined = size && { width: size.width, height: size.height, transform: `scale(${scale})` };

  const handle = (axis: "x" | "y" | "both") => size && onSizeChange && (
    <div role="separator" tabIndex={0} aria-orientation={axis === "y" ? "horizontal" : "vertical"} aria-label={axis === "x" ? t.browser.width : axis === "y" ? t.browser.height : t.browser.viewport}
      aria-valuenow={axis === "y" ? size.height : size.width} aria-valuemin={200} aria-valuemax={3840} data-axis={axis} className="du-artifacts-viewport-handle"
      onPointerDown={(event) => { if (event.button !== 0) return; event.preventDefault(); event.currentTarget.setPointerCapture(event.pointerId); from.current = { x: event.clientX, y: event.clientY, width: size.width, height: size.height }; setDragging(true); }}
      onPointerMove={(event) => {
        const start = from.current;
        if (!start) return;
        // 画面居中摆，往一边拖，两边都在动，所以宽度要乘二。
        onSizeChange({ width: axis === "y" ? start.width : keepSize(start.width + ((event.clientX - start.x) * 2) / scale), height: axis === "x" ? start.height : keepSize(start.height + (event.clientY - start.y) / scale) });
      }}
      onLostPointerCapture={() => { from.current = undefined; setDragging(false); }}
      onKeyDown={(event) => {
        const step = event.shiftKey ? 50 : 10;
        const [dx, dy] = { ArrowRight: [step, 0], ArrowLeft: [-step, 0], ArrowDown: [0, step], ArrowUp: [0, -step] }[event.key] ?? [0, 0];
        if (!dx && !dy) return;
        event.preventDefault();
        event.stopPropagation();
        onSizeChange({ width: axis === "y" ? size.width : keepSize(size.width + (dx ?? 0)), height: axis === "x" ? size.height : keepSize(size.height + (dy ?? 0)) });
      }} />
  );

  return (
    <div style={style} ref={ref} className={cx("du-artifacts-viewport", className)} data-framed={size ? "" : undefined} data-fit={(size && zoom === "fit") || undefined} data-controlled={controlled || undefined} data-dragging={dragging || undefined}>
      <div ref={box}>
        <div className="du-artifacts-viewport-page" style={outer}>
          <div className="du-artifacts-viewport-inner" style={inner}>{children}</div>
          {overlay && <div className="du-artifacts-viewport-over">{overlay}</div>}
          {handle("x")}{handle("y")}{handle("both")}
          {dragging && size && <output className="du-artifacts-viewport-size">{size.width} × {size.height}</output>}
        </div>
      </div>
    </div>
  );
}

/* ---------- 整个浏览器 ---------- */

export interface BrowserPanel {
  id: string;
  label: string;
  icon?: IconSource;
  count?: number;
  /** 有报错时数字变红。 */
  tone?: "danger";
  render: () => ReactNode;
}

export interface BrowserWorkbenchProps extends RootProps<HTMLElement> {
  label?: string | undefined;
  tabs?: ReactNode;
  address?: ReactNode;
  /** 贴在画面上方的一条：谁在操作、设备尺寸。 */
  banner?: ReactNode;
  children: ReactNode;
  /** 底部的开发面板：控制台、网络、服务。 */
  panels?: readonly BrowserPanel[] | undefined;
  panel?: string | null | undefined;
  onPanelChange?: ((panel: string | null) => void) | undefined;
  /** 右侧：批注、元素、助手的动作。 */
  side?: ReactNode;
}

/** 把标签、地址栏、画面、开发面板、侧栏装在一起。每一块都可以单独用，也可以换成自己的。 */
export function BrowserWorkbench({ label, tabs, address, banner, children, panels = [], panel, onPanelChange, side, className, style, ref }: BrowserWorkbenchProps) {
  const t = useArtifactWords();
  const [open, setOpen] = useControlled<string | null>(panel, null, onPanelChange);
  const current = panels.find((item) => item.id === open);
  const root = useRef<HTMLElement>(null);
  const outer = useMergedRef(root, ref);
  const size = useElementSize(root);
  return (
    <section style={style} ref={outer} aria-label={label ?? t.browser.title} data-narrow={(size && size.width < 640) || undefined} className={cx("du-artifacts-browser", className)}>
      {tabs}
      {address}
      {banner}
      <div className="du-artifacts-browser-body">
        <div className="du-artifacts-browser-main">
          {children}
          {panels.length > 0 && (
            <div className="du-artifacts-browser-dock" data-open={current ? "" : undefined}>
              <div role="group" aria-label={t.browser.panels}>
                {panels.map((item) => (
                  <button key={item.id} type="button" aria-expanded={item.id === open} onClick={() => setOpen(item.id === open ? null : item.id)}>
                    {renderIcon(item.icon, "sm")}{item.label}{item.count ? <small data-tone={item.tone}>{item.count > 99 ? "99+" : item.count}</small> : null}
                  </button>
                ))}
                {current && <IconButton icon="chevronDown" label={t.browser.closePanel} size="xs" onClick={() => setOpen(null)} />}
              </div>
              {current && <div>{current.render()}</div>}
            </div>
          )}
        </div>
        {side && <aside>{side}</aside>}
      </div>
    </section>
  );
}
