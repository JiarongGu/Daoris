import { useEffect, useId, useLayoutEffect, useRef, useState } from "react";
import type { KeyboardEvent, MouseEvent, ReactNode } from "react";
import { Empty } from "../foundation/empty.tsx";
import { Badge } from "../foundation/status.tsx";
import { Icon } from "../foundation/icon.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import type { Awaitable, TimeInput } from "./types.ts";
import type { InboxFilter, InboxItem } from "./inboxModel.ts";
import { INBOX_FILTERS, snoozeChoices } from "./inboxModel.ts";
import { Avatar } from "./People.tsx";
import { useAnnouncer, useControlled, useNow } from "./internal/hooks.ts";
import { hasModifier, isComposing, messageOf } from "./internal/util.ts";
import { clock, dayHeading, fullTime, relativeTime, toTime } from "./internal/time.ts";
import { LiveRegion, Notice, Skeleton, UndoBar } from "./internal/Feedback.tsx";
import { MenuButton } from "./internal/Menu.tsx";
import "./styles/base.css";
import "./styles/inbox.css";

export interface InboxProps {
  items: readonly InboxItem[];
  title?: string;
  openId?: string | null;
  defaultOpenId?: string | null;
  onOpenChange?: (id: string | null) => void;
  onReadChange?: (ids: string[], unread: boolean) => Awaitable<unknown>;
  onArchive?: (ids: string[]) => Awaitable<unknown>;
  /** 给了它，归档后可以撤销。 */
  onRestore?: (ids: string[]) => Awaitable<unknown>;
  onSnooze?: (ids: string[], until: Date) => Awaitable<unknown>;
  onAction?: (itemId: string, actionId: string) => Awaitable<unknown>;
  filters?: readonly InboxFilter[];
  defaultFilter?: string;
  searchable?: boolean;
  /** 给了它就是左右两栏，窄时改为进入与返回。 */
  renderDetail?: (item: InboxItem) => ReactNode;
  loading?: boolean;
  error?: string;
  onRetry?: () => void;
  onLoadMore?: () => Awaitable<unknown>;
  now?: TimeInput;
}

export function Inbox({
  items, title = "收件箱", openId, defaultOpenId = null, onOpenChange, onReadChange, onArchive, onRestore, onSnooze, onAction,
  filters = INBOX_FILTERS, defaultFilter, searchable = true, renderDetail, loading = false, error, onRetry, onLoadMore, now,
}: InboxProps) {
  const id = useId();
  const at = useNow(now);
  const root = useRef<HTMLElement>(null);
  const wanted = useRef<string | null>(null);
  const pivot = useRef<string | null>(null);
  const [filterId, setFilterId] = useState(defaultFilter ?? filters[0]?.id ?? "all");
  const [query, setQuery] = useState("");
  const [open, setOpen] = useControlled<string | null>(openId, defaultOpenId, onOpenChange);
  const [current, setCurrent] = useState<string | null>(null);
  const [checked, setChecked] = useState<readonly string[]>([]);
  const [busy, setBusy] = useState<ReadonlySet<string>>(new Set());
  const [failure, setFailure] = useState<{ text: string; retry: () => void } | null>(null);
  const [archived, setArchived] = useState<readonly string[]>([]);
  const [message, announce] = useAnnouncer();

  const filter = filters.find((entry) => entry.id === filterId) ?? filters[0];
  const needle = query.trim().toLowerCase();
  // 正打开的那条即使刚变成已读、不再符合「未读」，也留在列表里，不从眼前消失
  const rows = items
    .filter((item) => !filter || filter.test(item) || (item.id === open && filter.id === "unread"))
    .filter((item) => !needle || [item.title, item.body ?? "", item.source ?? "", ...(item.actors ?? []).map((person) => person.name)].some((text) => text.toLowerCase().includes(needle)))
    .sort((a, b) => toTime(b.at) - toTime(a.at));
  const ids = rows.map((item) => item.id);
  const roving = current !== null && ids.includes(current) ? current : ids[0] ?? null;
  const marked = checked.filter((item) => ids.includes(item));
  const opened = items.find((item) => item.id === open) ?? null;
  const split = renderDetail !== undefined;

  const rowOf = (itemId: string) => [...(root.current?.querySelectorAll<HTMLElement>("[data-inbox-row]") ?? [])].find((el) => el.dataset.inboxRow === itemId);
  const focusRow = (itemId: string | undefined) => {
    if (itemId === undefined) return;
    setCurrent(itemId);
    rowOf(itemId)?.focus();
  };
  useLayoutEffect(() => {
    const target = wanted.current;
    if (target === null || !ids.includes(target)) return;
    wanted.current = null;
    rowOf(target)?.focus();
  });
  // 打开一条就算看过；停留在同一条时不重复上报
  const readRef = useRef(onReadChange);
  useEffect(() => {
    readRef.current = onReadChange;
  });
  const openedUnread = opened?.unread === true;
  useEffect(() => {
    if (open !== null && openedUnread) void Promise.resolve(readRef.current?.([open], false)).catch(() => undefined);
    // 只在换了一条时执行：看着它又手动标成未读，不该马上被改回已读
  }, [open]);

  const perform = async (targets: readonly string[], what: string, work: () => unknown): Promise<boolean> => {
    setFailure(null);
    setBusy((last) => new Set([...last, ...targets]));
    try {
      await work();
      return true;
    } catch (reason) {
      setFailure({ text: `${what}没有成功：${messageOf(reason)}`, retry: () => void perform(targets, what, work) });
      return false;
    } finally {
      setBusy((last) => new Set([...last].filter((item) => !targets.includes(item))));
    }
  };

  /** 移走几条之后，焦点落到下一条还在的。 */
  const leave = (targets: readonly string[]) => {
    const last = Math.max(...targets.map((item) => ids.indexOf(item)));
    const next = ids.slice(last + 1).find((item) => !targets.includes(item)) ?? ids.slice(0, Math.max(last, 0)).reverse().find((item) => !targets.includes(item)) ?? null;
    if (root.current?.contains(document.activeElement)) wanted.current = next;
    setCurrent(next);
    setChecked((list) => list.filter((item) => !targets.includes(item)));
    if (open !== null && targets.includes(open)) setOpen(split ? next : null);
  };
  const archive = async (targets: readonly string[]) => {
    if (!onArchive || targets.length === 0) return;
    leave(targets);
    if (await perform(targets, "归档", () => onArchive([...targets]))) {
      announce(`已归档 ${targets.length} 条`);
      if (onRestore) setArchived([...targets]);
    }
  };
  const snooze = async (targets: readonly string[], until: Date, label: string) => {
    if (!onSnooze) return;
    leave(targets);
    if (await perform(targets, "稍后提醒", () => onSnooze([...targets], until))) announce(`${label}再提醒`);
  };
  const setUnread = (targets: readonly string[], unread: boolean) => {
    if (!onReadChange || targets.length === 0) return;
    void perform(targets, unread ? "标为未读" : "标为已读", () => onReadChange([...targets], unread));
    announce(unread ? "已标为未读" : "已标为已读");
  };
  const check = (itemId: string, range: boolean) => {
    const from = pivot.current === null ? -1 : ids.indexOf(pivot.current);
    const to = ids.indexOf(itemId);
    if (range && from >= 0) setChecked([...new Set([...marked, ...ids.slice(Math.min(from, to), Math.max(from, to) + 1)])]);
    else setChecked(marked.includes(itemId) ? marked.filter((item) => item !== itemId) : [...marked, itemId]);
    pivot.current = itemId;
  };
  const snoozeEntries = (targets: readonly string[]) => snoozeChoices(at).map((choice) => ({
    id: choice.id,
    label: choice.label,
    hint: `${choice.until.getMonth() + 1}月${choice.until.getDate()}日 ${clock(choice.until.getTime())}`,
    onSelect: () => void snooze(targets, choice.until, choice.label),
  }));

  const onRowKey = (event: KeyboardEvent<HTMLElement>, item: InboxItem, index: number) => {
    if (event.target !== event.currentTarget || isComposing(event) || hasModifier(event)) return;
    const targets = marked.length > 0 ? marked : [item.id];
    switch (event.key) {
      case "ArrowDown": case "j": focusRow(ids[index + 1]); break;
      case "ArrowUp": case "k": focusRow(ids[index - 1]); break;
      case "Home": focusRow(ids[0]); break;
      case "End": focusRow(ids[ids.length - 1]); break;
      case "Enter": setOpen(item.id); break;
      case " ": case "x": check(item.id, event.shiftKey); break;
      case "e": case "Delete": void archive(targets); break;
      case "u": setUnread(targets, !item.unread); break;
      case "Escape":
        if (marked.length > 0) setChecked([]);
        else if (open !== null) setOpen(null);
        else return;
        break;
      default: return;
    }
    event.preventDefault();
    event.stopPropagation();
  };
  const onRowClick = (event: MouseEvent<HTMLElement>, item: InboxItem) => {
    if (event.target instanceof Element && event.target.closest("button, a, input, label, [popover]")) return;
    if (event.shiftKey || event.ctrlKey || event.metaKey) check(item.id, event.shiftKey);
    else setOpen(item.id);
    setCurrent(item.id);
  };

  const groups: Array<{ heading: string; rows: InboxItem[] }> = [];
  for (const item of rows) {
    const heading = dayHeading(item.at, at);
    const last = groups[groups.length - 1];
    if (last?.heading === heading) last.rows.push(item);
    else groups.push({ heading, rows: [item] });
  }

  const row = (item: InboxItem) => {
    const index = ids.indexOf(item.id);
    const lead = item.actors?.[0];
    const others = (item.actors?.length ?? 0) - 1;
    const on = marked.includes(item.id);
    const working = busy.has(item.id);
    return (
      <li
        key={item.id}
        className="du-workspace-inbox-row"
        data-inbox-row={item.id}
        data-unread={item.unread || undefined}
        data-open={item.id === open || undefined}
        data-checked={on || undefined}
        aria-busy={working || undefined}
        aria-current={item.id === open || undefined}
        aria-label={[item.unread && "未读", item.waiting && "待你处理", lead?.name, item.title, relativeTime(item.at, at)].filter(Boolean).join("，")}
        aria-describedby={`${id}-keys`}
        tabIndex={item.id === roving ? 0 : -1}
        onFocus={(event) => event.target === event.currentTarget && setCurrent(item.id)}
        onKeyDown={(event) => onRowKey(event, item, index)}
        onClick={(event) => onRowClick(event, item)}
      >
        <span className="du-workspace-inbox-lead">
          {lead ? <Avatar person={lead} size="md" decorative /> : <span className="du-workspace-inbox-icon">{item.icon ?? <Icon name="bell" />}</span>}
          <span className="du-workspace-check du-workspace-inbox-check">
            <input type="checkbox" tabIndex={-1} checked={on} aria-label={`选择「${item.title}」`} onClick={(event) => check(item.id, event.shiftKey)} onChange={() => undefined} />
            <Icon name="check" size="xs" />
          </span>
        </span>
        <div className="du-workspace-inbox-main">
          <p className="du-workspace-inbox-line">
            {lead && <b>{lead.name}{others > 0 && ` 等 ${others + 1} 人`}</b>}
            <span>{item.title}</span>
          </p>
          {item.body && <p className="du-workspace-inbox-body">{item.body}</p>}
          <div className="du-workspace-facts">
            {item.waiting && <Badge tone="accent">待你处理</Badge>}
            {item.mentioned && <span>提到你</span>}
            {item.source && <span>{item.source}</span>}
            <time title={fullTime(item.at)}>{relativeTime(item.at, at)}</time>
          </div>
          {item.actions && item.actions.length > 0 && onAction && (
            <div className="du-workspace-row">
              {item.actions.map((entry) => (
                <Button key={entry.id} size="sm" variant={entry.tone === "primary" || entry.tone === "danger" ? "solid" : "outline"} tone={entry.tone === "danger" ? "danger" : undefined} disabled={working} onClick={() => void perform([item.id], entry.label, () => onAction(item.id, entry.id))}>{entry.label}</Button>
              ))}
            </div>
          )}
        </div>
        <span className="du-workspace-inbox-tools du-workspace-reveal">
          {onReadChange && (
            <IconButton size="xs" icon={<span className="du-workspace-inbox-dot" data-hollow={!item.unread || undefined} />} label={item.unread ? "标为已读" : "标为未读"} tabIndex={item.id === roving ? 0 : -1} onClick={() => setUnread([item.id], !item.unread)} />
          )}
          {onSnooze && <MenuButton icon="clock" label="稍后提醒" size="xs" tabIndex={item.id === roving ? 0 : -1} entries={snoozeEntries([item.id])} />}
          {onArchive && <IconButton size="xs" icon="archive" label="归档" tabIndex={item.id === roving ? 0 : -1} onClick={() => void archive([item.id])} />}
        </span>
        {item.unread && <span className="du-workspace-inbox-unread" aria-hidden="true" />}
      </li>
    );
  };

  const anyUnread = marked.some((itemId) => items.find((item) => item.id === itemId)?.unread);

  return (
    <section ref={root} className="du-workspace-root du-workspace-inbox" aria-label={title} data-split={split || undefined} data-detail={(split && opened !== null) || undefined}>
      <div className="du-workspace-inbox-side">
        <header className="du-workspace-inbox-head">
          {marked.length > 0 ? (
            <div className="du-workspace-row" role="toolbar" aria-label="对选中的几条">
              <IconButton size="xs" icon="close" label="取消选择" onClick={() => setChecked([])} />
              <span className="du-workspace-count" role="status">已选 {marked.length} 条</span>
              <span className="du-workspace-row du-workspace-push">
                {onReadChange && <Button size="sm" variant="ghost" onClick={() => setUnread(marked, !anyUnread)}>{anyUnread ? "标为已读" : "标为未读"}</Button>}
                {onSnooze && <MenuButton icon="clock" label="稍后提醒" entries={snoozeEntries(marked)} />}
                {onArchive && <Button size="sm" variant="ghost" icon="archive" onClick={() => void archive(marked)}>归档</Button>}
              </span>
            </div>
          ) : (
            <div className="du-workspace-row">
              <h3>{title}</h3>
              {onReadChange && items.some((item) => item.unread) && (
                <Button size="sm" variant="ghost" className="du-workspace-push" onClick={() => setUnread(items.filter((item) => item.unread).map((item) => item.id), false)}>全部已读</Button>
              )}
            </div>
          )}
          {searchable && (
            <label className="du-workspace-search">
              <Icon name="search" size="sm" />
              <input
                type="search"
                value={query}
                placeholder="搜索"
                aria-label={`搜索${title}`}
                onChange={(event) => setQuery(event.target.value)}
                onKeyDown={(event) => {
                  if (isComposing(event)) return;
                  if (event.key === "Escape" && query) {
                    event.preventDefault();
                    event.stopPropagation();
                    setQuery("");
                  } else if (event.key === "ArrowDown") {
                    event.preventDefault();
                    focusRow(ids[0]);
                  }
                }}
              />
            </label>
          )}
          {filters.length > 1 && (
            <div className="du-workspace-filters" role="group" aria-label="筛选">
              {filters.map((entry) => {
                const count = entry.id === "all" ? 0 : items.filter(entry.test).length;
                return (
                  <button key={entry.id} type="button" aria-pressed={entry.id === filter?.id} onClick={() => setFilterId(entry.id)}>
                    {entry.label}
                    {count > 0 && <span>{count}</span>}
                  </button>
                );
              })}
            </div>
          )}
        </header>
        {failure && <Notice onRetry={failure.retry} onDismiss={() => setFailure(null)}>{failure.text}</Notice>}
        <p id={`${id}-keys`} hidden>回车打开，空格选择，E 归档，U 切换未读。</p>
        <div className="du-workspace-inbox-list">
          {error ? <Notice onRetry={onRetry}>{error}</Notice> : loading ? <Skeleton rows={6} label="正在载入收件箱" /> : rows.length === 0 ? (
            <Empty art={<Icon name="inbox" size="lg" />} title={needle ? `没有找到「${query.trim()}」` : filter?.empty ?? "没有内容"} actions={needle ? <Button size="sm" onClick={() => setQuery("")}>清除搜索</Button> : undefined} />
          ) : (
            <>
              {groups.map((group) => (
                <div key={group.heading}>
                  <h4 className="du-workspace-day">{group.heading}</h4>
                  <ul>{group.rows.map(row)}</ul>
                </div>
              ))}
              {onLoadMore && !needle && <Button size="sm" variant="ghost" busy={busy.has("du-more")} onClick={() => void perform(["du-more"], "载入", onLoadMore)}>载入更早的</Button>}
            </>
          )}
        </div>
        {archived.length > 0 && onRestore && (
          <UndoBar
            key={archived.join()}
            onExpire={() => setArchived([])}
            onUndo={() => {
              const back = archived;
              wanted.current = back[0] ?? null;
              setArchived([]);
              void perform(back, "撤销归档", () => onRestore([...back])).then((ok) => {
                if (!ok) wanted.current = null;
              });
            }}
          >
            已归档 {archived.length} 条
          </UndoBar>
        )}
      </div>
      {split && (
        <div className="du-workspace-inbox-detail">
          {opened ? (
            <>
              <Button size="sm" variant="ghost" icon="chevronLeft" className="du-workspace-inbox-back" onClick={() => {
                  wanted.current = opened.id;
                  setOpen(null);
                }}>
                返回{title}
              </Button>
              {renderDetail?.(opened)}
            </>
          ) : <Empty art={<Icon name="inbox" size="lg" />} title="选一条来看" description="也可以用上下键移动，回车打开。" />}
        </div>
      )}
      <LiveRegion message={message} />
    </section>
  );
}
