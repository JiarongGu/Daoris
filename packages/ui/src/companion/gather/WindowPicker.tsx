import type { RootProps } from "../../foundation/utils.ts";
import { useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import {
  Badge, Button, cx, Empty, ErrorState, fold, IconButton, Icon, InlineMessage, isComposing, neighbour, Picture, pinyinInitials, SearchField, Segmented, Skeleton, Switch, useActing, useControlled,
} from "../base.ts";
import type { CaptureScope, CaptureTarget, Handled } from "../types.ts";
import { AppMark } from "../window/AppMark.tsx";
import { useCompanionWords } from "../words.tsx";
import "./windows.css";

export interface WindowShare {
  targets: CaptureTarget[];
  /** 取多大范围，几个窗口都支持的才能选。 */
  scope?: string;
  /** 窗口变了也跟着更新；假就是只取现在这一次。 */
  follow: boolean;
}

export interface WindowPickerProps extends RootProps<HTMLElement> {
  targets: readonly CaptureTarget[];
  /** permission 是系统还没有许可看屏幕。 */
  state?: "ready" | "loading" | "failed" | "permission";
  error?: string;
  multiple?: boolean;
  value?: readonly string[];
  defaultValue?: readonly string[];
  onChange?: (ids: readonly string[]) => void;
  scope?: string;
  onScopeChange?: (scope: string) => void;
  /** 能不能跟着窗口更新。不能就不显示这个开关。 */
  followable?: boolean;
  defaultFollow?: boolean;
  onShare: (share: WindowShare) => Handled;
  onCancel?: () => void;
  onRefresh?: () => Handled;
  onGrant?: () => Handled;
  /** 底栏左边多出来的内容。 */
  end?: ReactNode;
}

const none: readonly string[] = [];
const found = (target: CaptureTarget, query: string): boolean => {
  const text = `${target.app?.name ?? ""} ${target.title}`;
  const [plain, heads] = [fold(text), pinyinInitials(text)];
  return fold(query).split(/\s+/u).filter(Boolean).every((part) => plain.includes(part) || heads.includes(part));
};

/** 几个窗口都有的范围。有一个不支持就不列。 */
function sharedScopes(targets: readonly CaptureTarget[]): readonly CaptureScope[] {
  const [first, ...rest] = targets;
  return first?.scopes?.filter((scope) => rest.every((target) => target.scopes?.some((other) => other.id === scope.id && !other.unavailable))) ?? [];
}

/** 从打开着的窗口里挑要看的，再定取多大范围、要不要跟着更新。 */
export function WindowPicker({
  targets, state = "ready", error, multiple, value, defaultValue = none, onChange, scope, onScopeChange, followable, defaultFollow = false,
  onShare, onCancel, onRefresh, onGrant, end, className, style, ref,
}: WindowPickerProps) {
  const words = useCompanionWords();
  const acting = useActing(words.failed);
  const grid = useRef<HTMLDivElement>(null);
  const [chosen, setChosen] = useControlled<readonly string[]>(value, defaultValue, onChange);
  const [query, setQuery] = useState("");
  const [area, setArea] = useControlled<string | undefined>(scope, undefined, (next) => { if (next !== undefined) onScopeChange?.(next); });
  const [follow, setFollow] = useState(defaultFollow);
  const [here, setHere] = useState<string>();

  const shown = useMemo(() => targets.filter((target) => found(target, query)), [targets, query]);
  // 窗口可能刚关掉，留着的编号不算数。
  const picked = targets.filter((target) => chosen.includes(target.id) && !target.unavailable);
  const scopes = sharedScopes(picked);
  const range = scopes.find((item) => item.id === area && !item.unavailable) ?? scopes.find((item) => !item.unavailable);
  const stop = shown.find((target) => target.id === here) ?? shown.find((target) => chosen.includes(target.id)) ?? shown[0];

  const share = (list: CaptureTarget[]) => {
    if (list.length === 0) return;
    const own = sharedScopes(list);
    const use = own.find((item) => item.id === range?.id) ?? own.find((item) => !item.unavailable);
    void acting.run("share", () => onShare({ targets: list, follow: Boolean(followable && follow), ...(use ? { scope: use.id } : {}) }));
  };
  const toggle = (target: CaptureTarget) => {
    if (target.unavailable) return;
    acting.clear();
    const on = chosen.includes(target.id);
    setChosen(multiple ? (on ? chosen.filter((id) => id !== target.id) : [...chosen, target.id]) : [target.id]);
  };
  const keys = (event: KeyboardEvent) => {
    const cards = [...grid.current?.querySelectorAll<HTMLElement>("[data-target]") ?? []];
    const at = cards.indexOf((event.target as HTMLElement).closest<HTMLElement>("[data-target]")!);
    if (at < 0 || isComposing(event) || !/^(?:Arrow|Home$|End$)/u.test(event.key)) return;
    event.preventDefault();
    const next = cards[neighbour(cards.map((card) => card.getBoundingClientRect()), at, event.key)];
    next?.focus();
    next?.scrollIntoView({ block: "nearest" });
  };

  const groups = [["screens", shown.filter((target) => target.kind === "screen")], ["windows", shown.filter((target) => target.kind === "window")]] as const;
  let body: ReactNode;
  if (state === "permission") {
    body = <Empty title={words.windows.permission} description={error} actions={onGrant && <Button variant="solid" icon="unlock" busy={acting.busy === "grant"} onClick={() => { void acting.run("grant", onGrant); }}>{words.windows.grant}</Button>} />;
  } else if (state === "failed") {
    body = <ErrorState title={words.windows.failed} description={error} onRetry={onRefresh && (() => acting.run("refresh", onRefresh))} />;
  } else if (state === "loading" && targets.length === 0) {
    body = <div className="du-companion-windows-grid" role="status" aria-label={words.windows.loading}>{Array.from({ length: 4 }, (_, at) => <Skeleton key={at} shape="block" height={150} />)}</div>;
  } else if (shown.length === 0) {
    body = query
      ? <Empty title={words.windows.noMatch(query)} actions={<Button onClick={() => setQuery("")}>{words.windows.clear}</Button>} />
      : <Empty title={words.windows.none} description={words.windows.noneDetail} />;
  } else {
    body = groups.map(([name, list]) => list.length > 0 && (
      <div key={name} role="group" aria-label={words.windows[name]}>
        {groups[0][1].length > 0 && <h3 aria-hidden="true">{words.windows[name]}</h3>}
        <div className="du-companion-windows-grid">
          {list.map((target) => {
            const on = chosen.includes(target.id) && !target.unavailable;
            const note = target.unavailable ?? (target.minimized ? words.windows.minimized : undefined);
            return (
              <button key={target.id} type="button" data-target="" tabIndex={target === stop ? 0 : -1} aria-pressed={on} aria-disabled={target.unavailable ? true : undefined} className="du-companion-windows-card"
                aria-label={[target.app?.name, target.title, target.active && words.windows.active, note].filter(Boolean).join("，")}
                onFocus={() => setHere(target.id)} onClick={() => toggle(target)} onDoubleClick={() => { if (!target.unavailable) share(multiple ? [...picked.filter((item) => item.id !== target.id), target] : [target]); }}>
                <span className="du-companion-windows-view">
                  {target.preview ? <Picture src={target.preview} alt="" ratio={16 / 10} fit="cover" focus="top" /> : target.app ? <AppMark app={target.app} size="lg" /> : <Icon name="monitor" size="xl" />}
                  {on && <span className="du-companion-windows-check"><Icon name="check" size="sm" /></span>}
                  {target.active && <Badge size="sm" tone="accent" className="du-companion-windows-active">{words.windows.active}</Badge>}
                </span>
                <span className="du-companion-windows-name">
                  {target.app && target.preview && <AppMark app={target.app} size="xs" />}
                  <span><span>{target.title}</span><span>{note ?? target.app?.name}</span></span>
                </span>
              </button>
            );
          })}
        </div>
      </div>
    ));
  }
  const ready = state === "ready" || (state === "loading" && targets.length > 0);
  return (
    <section style={style} ref={ref} aria-label={words.windows.list} className={cx("du-companion-windows", className)}>
      {ready && (
        <div className="du-companion-windows-head">
          <SearchField size="sm" value={query} onChange={setQuery} label={words.windows.search} />
          {onRefresh && <IconButton size="sm" icon="refresh" label={words.windows.refresh} busy={state === "loading" || acting.busy === "refresh"} onClick={() => { void acting.run("refresh", onRefresh); }} />}
        </div>
      )}
      <div ref={grid} className="du-companion-windows-body" onKeyDown={keys}>{body}</div>
      {ready && (
        <footer className="du-companion-windows-foot">
          {scopes.length > 1 && range && (
            <Segmented size="sm" aria-label={words.windows.scope} value={range.id} onChange={(next) => setArea(next)}
              options={scopes.map((item) => ({ value: item.id, label: item.label, disabled: Boolean(item.unavailable) }))} />
          )}
          {followable && <Switch size="sm" checked={follow} onChange={(next) => setFollow(next)} label={words.windows.follow} description={words.windows.followDetail} />}
          {end}
          <div className="du-companion-windows-acts">
            <span role="status">{acting.error ? <InlineMessage tone="danger" live={false}>{acting.error}</InlineMessage> : words.windows.chosen(picked.length)}</span>
            {onCancel && <Button size="sm" variant="ghost" onClick={onCancel}>{words.cancel}</Button>}
            <Button size="sm" variant="solid" disabled={picked.length === 0} busy={acting.busy === "share"} onClick={() => share(picked)}>{picked.length > 1 ? words.windows.useMany(picked.length) : words.windows.use}</Button>
          </div>
        </footer>
      )}
    </section>
  );
}
