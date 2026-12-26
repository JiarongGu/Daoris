import type { RootProps } from "../../foundation/utils.ts";
import { CheckInput } from "../../foundation/check.tsx";
import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useAct } from "../core/act.ts";
import { formatBytes } from "../core/format.ts";
import { Button, CopyButton, cx, Icon, IconButton, Spinner, useSharedWords, type IconName } from "../core/foundation.ts";
import type { ContentTarget, When } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import type { ConsoleLevel, ElementFacts } from "./PreviewFrame.tsx";
import { Menu } from "../../navigation/overlay/Menu.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { NativeSelect } from "../../foundation/input.tsx";
import "./inspect.css";

export interface ConsoleEntry {
  id: string;
  level: ConsoleLevel;
  text: string;
  source?: string;
  at?: When;
  /** 连着重复了几次。 */
  count?: number;
}

/** 把新的一条接到后面；和上一条一样就只加次数，最多留 limit 条。 */
export function appendConsole(entries: readonly ConsoleEntry[], entry: ConsoleEntry, limit = 500): ConsoleEntry[] {
  const last = entries.at(-1);
  if (last && last.level === entry.level && last.text === entry.text) return [...entries.slice(0, -1), { ...last, count: (last.count ?? 1) + 1 }];
  return [...entries, entry].slice(-limit);
}

export interface ConsolePanelProps extends RootProps {
  entries: readonly ConsoleEntry[];
  onClear?: (() => void) | undefined;
  /** 把挑出来的报错交给助手。 */
  onSend?: ((entries: readonly ConsoleEntry[]) => unknown) | undefined;
}

const levelIcons: Record<ConsoleLevel, IconName> = { log: "chevronRight", info: "info", warn: "warning", error: "alert" };

/** 控制台。新的在下面，停在底部时自动跟着走，往上翻就不再拽你下来。 */
export function ConsolePanel({ entries, onClear, onSend, className, style, ref }: ConsolePanelProps) {
  const t = useArtifactWords();
  const [level, setLevel] = useState<"all" | "warn" | "error">("all");
  const [query, setQuery] = useState("");
  const list = useRef<HTMLOListElement>(null);
  const following = useRef(true);
  const act = useAct(onSend);
  const needle = query.trim().toLocaleLowerCase();
  const shown = entries.filter((entry) => (level === "all" || entry.level === level || (level === "warn" && entry.level === "error")) && (!needle || entry.text.toLocaleLowerCase().includes(needle)));
  const errors = entries.filter((entry) => entry.level === "error");
  useEffect(() => { const node = list.current; if (node && following.current) node.scrollTop = node.scrollHeight; }, [shown.length]);
  return (
    <div style={style} ref={ref} className={cx("du-artifacts-console", className)}>
      <header>
        <NativeSelect size="xs" label={t.inspect.level} value={level} onChange={(value) => setLevel(value as typeof level)} options={[{ value: "all", label: t.inspect.all }, { value: "warn", label: t.inspect.warnings }, { value: "error", label: t.inspect.errors }]} />
        <SearchField size="sm" label={t.inspect.filter} value={query} onChange={setQuery} />
        {onSend && errors.length > 0 && <Button size="xs" variant="soft" tone="accent" icon="sparkle" busy={act.busy} hint={act.error} onClick={() => void act.run(errors)}>{t.inspect.sendErrors}</Button>}
        <CopyButton size="xs" label={t.inspect.copyAll} value={() => shown.map((entry) => `[${entry.level}] ${entry.text}`).join("\n")} />
        {onClear && <IconButton icon="ban" label={t.inspect.clear} size="xs" onClick={onClear} />}
      </header>
      {shown.length === 0 ? <p className="du-artifacts-quiet">{entries.length === 0 ? t.inspect.noConsole : t.inspect.noMatch}</p> : (
        <ol ref={list} role="log" aria-label={t.inspect.console} tabIndex={0} onScroll={(event) => { const node = event.currentTarget; following.current = node.scrollHeight - node.scrollTop - node.clientHeight < 24; }}>
          {shown.map((entry) => (
            <li key={entry.id} data-level={entry.level}>
              <Icon name={levelIcons[entry.level]} size="sm" label={entry.level === "log" ? "" : entry.level} />
              <pre>{entry.text}</pre>
              {(entry.count ?? 1) > 1 && <small>{entry.count}</small>}
              {entry.source && <span>{entry.source}</span>}
            </li>
          ))}
        </ol>
      )}
    </div>
  );
}

export interface NetworkEntry {
  id: string;
  method: string;
  address: string;
  /** 还没回来就不给。 */
  status?: number;
  kind?: string;
  bytes?: number;
  milliseconds?: number;
  /** 没到服务器就断了，或被策略拦下。 */
  error?: string;
}

export interface NetworkPanelProps extends RootProps {
  entries: readonly NetworkEntry[];
  onClear?: (() => void) | undefined;
  /** 选中一条时在下面显示的详情，请求头、内容由应用画。 */
  renderDetail?: ((entry: NetworkEntry) => ReactNode) | undefined;
}

/** 网络请求。时间条按最慢的那条折算，一眼能看出谁拖了后腿。 */
export function NetworkPanel({ entries, onClear, renderDetail, className, style, ref }: NetworkPanelProps) {
  const t = useArtifactWords();
  const { locale } = useSharedWords();
  const [query, setQuery] = useState("");
  const [only, setOnly] = useState(false);
  const [open, setOpen] = useState<string>();
  const slowest = useMemo(() => Math.max(1, ...entries.map((entry) => entry.milliseconds ?? 0)), [entries]);
  const bad = (entry: NetworkEntry) => Boolean(entry.error) || (entry.status ?? 0) >= 400;
  const needle = query.trim().toLowerCase();
  const shown = entries.filter((entry) => (!only || bad(entry)) && (!needle || entry.address.toLowerCase().includes(needle)));
  const chosen = shown.find((entry) => entry.id === open);
  return (
    <div style={style} ref={ref} className={cx("du-artifacts-console", className)}>
      <header>
        <SearchField size="sm" label={t.inspect.filter} value={query} onChange={setQuery} />
        <label className="du-artifacts-console-only"><CheckInput checked={only} onChange={setOnly} />{t.inspect.onlyFailed}</label>
        {onClear && <IconButton icon="ban" label={t.inspect.clear} size="xs" onClick={onClear} />}
      </header>
      {shown.length === 0 ? <p className="du-artifacts-quiet">{entries.length === 0 ? t.inspect.noNetwork : t.inspect.noMatch}</p> : (
        <div className="du-artifacts-network" tabIndex={0} role="group" aria-label={t.inspect.network}>
          <table>
            <thead><tr><th scope="col">{t.inspect.address}</th><th scope="col">{t.inspect.status}</th><th scope="col">{t.inspect.kind}</th><th scope="col">{t.inspect.size}</th><th scope="col">{t.inspect.time}</th></tr></thead>
            <tbody>
              {shown.map((entry) => (
                <tr key={entry.id} data-bad={bad(entry) || undefined} data-on={entry.id === open || undefined} onClick={() => { if (renderDetail) setOpen(entry.id === open ? undefined : entry.id); }}>
                  <td>{renderDetail ? <button type="button" aria-expanded={entry.id === open} title={entry.address}><b>{entry.method}</b>{entry.address}</button> : <span title={entry.address}><b>{entry.method}</b>{entry.address}</span>}</td>
                  <td>{entry.error ? <span title={entry.error}>{entry.error}</span> : entry.status ?? <Spinner size="xs" label={t.inspect.pending} />}</td>
                  <td>{entry.kind}</td>
                  <td>{entry.bytes === undefined ? "" : formatBytes(entry.bytes, locale)}</td>
                  <td>{entry.milliseconds !== undefined && <span className="du-artifacts-network-time"><i style={{ width: `${(entry.milliseconds / slowest) * 100}%` }} />{entry.milliseconds} ms</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {chosen && renderDetail && <div className="du-artifacts-network-detail">{renderDetail(chosen)}</div>}
    </div>
  );
}

export interface ElementInspectorProps extends RootProps<HTMLElement> {
  target: ContentTarget;
  facts: ElementFacts;
  /** 走到上一层元素。 */
  onSelectPath?: ((locator: string) => void) | undefined;
  onAsk?: ((target: ContentTarget) => void) | undefined;
  onAnnotate?: ((target: ContentTarget) => void) | undefined;
  onReveal?: ((target: ContentTarget) => void) | undefined;
  onOpenSource?: ((target: ContentTarget) => void) | undefined;
  onClose?: (() => void) | undefined;
}

/** 点中的元素：是什么、多大、什么样式，以及接下来能做什么。 */
export function ElementInspector({ target, facts, onSelectPath, onAsk, onAnnotate, onReveal, onOpenSource, onClose, className, style, ref }: ElementInspectorProps) {
  const t = useArtifactWords();
  const names = t.inspect.styles as Record<string, string>;
  const colour = (value: string) => /^(?:rgb|#|oklch|color)/u.test(value);
  const styles = Object.entries(facts.styles).filter(([, value]) => value && value !== "normal" && value !== "0px" && value !== "none" && value !== "rgba(0, 0, 0, 0)");
  return (
    <section style={style} ref={ref} aria-label={t.inspect.element} className={cx("du-artifacts-element", className)}>
      <header>
        <div><strong>{target.label}</strong><code>&lt;{facts.tag}{facts.id && `#${facts.id}`}{facts.classes.map((name) => `.${name}`).join("")}&gt;</code></div>
        <span>{facts.width} × {facts.height}</span>
        {onClose && <IconButton icon="close" label={t.common.close} size="xs" onClick={onClose} />}
      </header>
      {facts.path.length > 1 && (
        <nav aria-label={t.inspect.path}>
          {facts.path.map((step, index) => {
            const own = index === facts.path.length - 1;
            return <span key={step.locator}>{index > 0 && <Icon name="chevronRight" size="xs" />}{onSelectPath && !own ? <button type="button" onClick={() => onSelectPath(step.locator)}>{step.label}</button> : <b>{step.label}</b>}</span>;
          })}
        </nav>
      )}
      {target.text && <p>{target.text}</p>}
      <dl>
        {styles.map(([name, value]) => (
          <div key={name}><dt>{names[name] ?? name}</dt><dd>{colour(value) && <i style={{ backgroundColor: value }} />}{value}</dd></div>
        ))}
      </dl>
      <footer>
        {onAsk && <Button size="sm" variant="solid" icon="sparkle" onClick={() => onAsk(target)}>{t.ask.edit}</Button>}
        {onAnnotate && <Button size="sm" icon="chat" onClick={() => onAnnotate(target)}>{t.ask.annotate}</Button>}
        <span>
          {onReveal && <IconButton icon="target" label={t.inspect.reveal} size="sm" onClick={() => onReveal(target)} />}
          {onOpenSource && <IconButton icon="code" label={t.inspect.source} size="sm" onClick={() => onOpenSource(target)} />}
          {target.locator && <CopyButton value={target.locator} label={t.inspect.copyLocator} />}
        </span>
      </footer>
    </section>
  );
}

export interface PreviewServer {
  id: string;
  name: string;
  /** 启动它的命令，照原样显示。 */
  command?: string;
  address?: string;
  status: "stopped" | "starting" | "running" | "failed" | "unhealthy";
  error?: string;
}

export interface ServerListProps extends RootProps {
  servers: readonly PreviewServer[];
  value?: string | undefined;
  onOpen?: ((server: PreviewServer) => void) | undefined;
  onStart?: ((server: PreviewServer) => unknown) | undefined;
  onStop?: ((server: PreviewServer) => unknown) | undefined;
  onRestart?: ((server: PreviewServer) => unknown) | undefined;
  onLogs?: ((server: PreviewServer) => void) | undefined;
  onConfigure?: (() => void) | undefined;
}

/** 本机的预览服务：起停、重启、看日志。端口占用这类问题直接写在那一行。 */
export function ServerList({ servers, value, onOpen, onStart, onStop, onRestart, onLogs, onConfigure, className, style, ref }: ServerListProps) {
  const t = useArtifactWords();
  const act = useAct((work: () => unknown) => work());
  return (
    <div style={style} ref={ref} className={cx("du-artifacts-servers", className)}>
      {act.error && <p role="alert">{act.error}</p>}
      {servers.length === 0 && <p className="du-artifacts-quiet">{t.server.none}</p>}
      <ul>
        {servers.map((server) => {
          const up = server.status === "running" || server.status === "unhealthy";
          return (
            <li key={server.id} data-status={server.status} data-on={server.id === value || undefined}>
              <i aria-hidden="true" />
              <div>
                <span>{up && onOpen ? <button type="button" onClick={() => onOpen(server)}>{server.name}</button> : <b>{server.name}</b>}<small>{t.server[server.status]}</small></span>
                <code>{up && server.address ? server.address : server.command}</code>
                {server.error && <small role="status" data-problem>{server.error}</small>}
              </div>
              {(server.status === "stopped" || server.status === "failed") && onStart && <Button size="xs" icon="play" onClick={() => void act.run(() => onStart(server))}>{t.server.start}</Button>}
              {server.status === "starting" && <Spinner size="sm" />}
              <Menu label={t.common.actionsOf(server.name)} align="end" trigger={<IconButton icon="more" label={t.common.moreActions} size="xs" />} entries={[
                up && onRestart && { id: "restart", label: t.server.restart, icon: "refresh", onSelect: () => act.run(() => onRestart(server)) },
                (up || server.status === "starting") && onStop && { id: "stop", label: t.server.stop, icon: "stop", onSelect: () => act.run(() => onStop(server)) },
                onLogs && { id: "logs", label: t.server.logs, icon: "terminal", onSelect: () => onLogs(server) },
              ]} />
            </li>
          );
        })}
      </ul>
      {onConfigure && <Button size="sm" variant="ghost" icon="sliders" onClick={onConfigure}>{t.server.configure}</Button>}
    </div>
  );
}

export interface Shot {
  id: string;
  label: string;
  /** 图片地址，或自己画的缩略图。 */
  image: string | ReactNode;
  at?: When;
}

export interface ShotStripProps extends Pick<RootProps, "className" | "style"> {
  shots: readonly Shot[];
  onOpen?: ((shot: Shot) => void) | undefined;
  onAttach?: ((shot: Shot) => unknown) | undefined;
  onDelete?: ((shot: Shot) => void) | undefined;
}

/** 截下来的画面，可以点开看大图，或带到对话里。看大图交给媒体目录的灯箱。 */
export function ShotStrip({ shots, onOpen, onAttach, onDelete, className, style }: ShotStripProps) {
  const t = useArtifactWords();
  if (shots.length === 0) return <p style={style} className={cx("du-artifacts-quiet", className)}>{t.inspect.noShots}</p>;
  return (
    <ul style={style} className={cx("du-artifacts-shots", className)}>
      {shots.map((shot) => (
        <li key={shot.id}>
          <button type="button" aria-label={shot.label} disabled={!onOpen} onClick={() => onOpen?.(shot)}>{typeof shot.image === "string" ? <img src={shot.image} alt="" /> : shot.image}</button>
          <div><span>{shot.label}</span>
            {onAttach && <IconButton icon="attach" label={t.inspect.attach} size="xs" onClick={() => void onAttach(shot)} />}
            {onDelete && <IconButton icon="trash" label={t.common.remove} size="xs" onClick={() => onDelete(shot)} />}
          </div>
        </li>
      ))}
    </ul>
  );
}
