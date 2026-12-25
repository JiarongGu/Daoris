import { useMemo, useState, type ReactNode } from "react";
import { Empty } from "../../foundation/empty.tsx";
import { Badge } from "../../foundation/status.tsx";
import { Button } from "../../foundation/button.tsx";
import { useNow } from "../../foundation/hooks.ts";
import { Icon } from "../../foundation/icon.tsx";
import type { Tone } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import { groupBy, matches } from "../core/text.ts";
import { daysApart, toTime } from "../core/time.ts";
import type { Awaitable, LoadStatus, RootProps } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorMark, Load, Section } from "../parts/basics.tsx";
import type { ProjectConversation } from "./types.ts";
import "../parts/parts.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { ConfirmDialog } from "../../navigation/overlay/Dialog.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import { Highlight } from "../../foundation/text.tsx";
import "./projects.css";

export interface ProjectConversationsProps extends RootProps {
  conversations: readonly ProjectConversation[];
  status?: LoadStatus;
  error?: string;
  onRetry?: () => void;
  onStart?: () => void;
  onOpen: (conversation: ProjectConversation) => void;
  onPin?: (conversation: ProjectConversation, pinned: boolean) => Awaitable;
  onRename?: (conversation: ProjectConversation, title: string) => Awaitable;
  /** 由宿主打开项目选择。 */
  onMove?: (conversation: ProjectConversation) => void;
  onMoveOut?: (conversation: ProjectConversation) => Awaitable;
  onDelete?: (conversation: ProjectConversation) => Awaitable;
  /** 列表上方，例如输入框。 */
  children?: ReactNode;
}

const tones: Record<NonNullable<ProjectConversation["state"]>, Tone> = { working: "accent", waiting: "warning", failed: "danger", done: "neutral" };

/** 项目里的对话，按时间分段。等人回答的会标出来。 */
export function ProjectConversations({ conversations, status = "ready", error, onRetry, onStart, onOpen, onPin, onRename, onMove, onMoveOut, onDelete, children, className, id }: ProjectConversationsProps) {
  const { threads: w, common } = useContextWords();
  const now = useNow(60_000);
  const [query, setQuery] = useState("");
  const [renaming, setRenaming] = useState<{ id: string; text: string }>();
  const [deleting, setDeleting] = useState<ProjectConversation>();
  const task = useTask();
  const groups = useMemo(() => {
    const shown = conversations.filter((each) => matches(query, each.title, each.preview)).sort((a, b) => toTime(b.updatedAt) - toTime(a.updatedAt));
    const order = [w.pinned, w.today, w.week, w.earlier];
    return groupBy(shown, (each) => {
      if (each.pinned) return w.pinned;
      const days = daysApart(toTime(each.updatedAt), now);
      return days <= 0 ? w.today : days < 7 ? w.week : w.earlier;
    }).sort(([a], [b]) => order.indexOf(a) - order.indexOf(b));
  }, [conversations, query, now, w]);
  const rename = (each: ProjectConversation) => {
    const title = renaming?.text.trim();
    if (!title || title === each.title) { setRenaming(undefined); return; }
    void task.run(() => onRename?.(each, title)).then((done) => { if (done) setRenaming(undefined); });
  };
  return (
    <Section id={id} className={className} title={w.title} actions={onStart && <Button size="sm" icon="compose" onClick={onStart}>{w.start}</Button>}>
      {children}
      {conversations.length > 5 && <SearchField label={w.search} value={query} onChange={setQuery} />}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <Load status={status} filled={conversations.length > 0} error={error} onRetry={onRetry}>
        {groups.map(([title, items]) => (
          <div key={title} className="du-context-stack du-context-stack-tight">
            <h3 className="du-context-label">{title}</h3>
            <ul className="du-context-lines">
              {items.map((each) => (
                <li key={each.id} className="du-context-thread du-context-hit">
                  {each.by ? <ActorMark actor={each.by} size="sm" /> : <Icon name="chat" size="md" className="du-context-faint" />}
                  <div className="du-context-grow">
                    {renaming?.id === each.id ? (
                      <input autoFocus className="du-context-inline du-context-over" aria-label={w.rename} value={renaming.text} onFocus={(event) => event.target.select()} onChange={(event) => setRenaming({ id: each.id, text: event.target.value })} onBlur={() => rename(each)}
                        onKeyDown={(event) => { if (event.nativeEvent.isComposing) return; if (event.key === "Enter") rename(each); if (event.key === "Escape") { event.stopPropagation(); setRenaming(undefined); } }} />
                    ) : (
                      <div className="du-context-row">
                        <button type="button" className="du-context-cover du-context-clip" data-unread={each.unread || undefined} onClick={() => onOpen(each)}><Highlight query={query}>{each.title}</Highlight></button>
                        {each.state && each.state !== "done" && <Badge tone={tones[each.state]} icon={each.state === "working" ? <i className="du-context-pulse" /> : undefined}>{w[each.state]}</Badge>}
                      </div>
                    )}
                    {each.preview && <p className="du-context-note du-context-clip"><Highlight query={query}>{each.preview}</Highlight></p>}
                  </div>
                  <Timestamp at={each.updatedAt} className="du-context-faint du-context-small" />
                  <div className="du-context-over">
                    <MenuButton label={`${each.title}，${common.more}`} entries={[
                      onPin && { id: "pin", label: each.pinned ? w.unpin : w.pinned, icon: "pin", onSelect: () => void task.run(() => onPin(each, !each.pinned)) },
                      onRename && { id: "rename", label: w.rename, icon: "edit", onSelect: () => setRenaming({ id: each.id, text: each.title }) },
                      onMove && { id: "move", label: w.move, icon: "folder", onSelect: () => onMove(each) },
                      onMoveOut && { id: "out", label: w.moveOut, icon: "logout", onSelect: () => void task.run(() => onMoveOut(each)) },
                      onDelete && { type: "separator" },
                      onDelete && { id: "delete", label: w.remove, icon: "trash", danger: true, onSelect: () => setDeleting(each) },
                    ]} />
                  </div>
                </li>
              ))}
            </ul>
          </div>
        ))}
        {groups.length === 0 && (query
          ? <Empty art={<Icon name="search" size="xl" />} title={common.nothingFound(query)} description={common.tryOther} />
          : <Empty art={<Icon name="chat" size="xl" />} title={w.empty} description={w.emptyHint} actions={onStart && <Button size="sm" icon="compose" onClick={onStart}>{w.start}</Button>} />)}
      </Load>
      {deleting && <ConfirmDialog open title={w.removeAsk(deleting.title)} confirmLabel={w.remove} tone="danger" onOpenChange={() => setDeleting(undefined)} onConfirm={() => onDelete?.(deleting)}>{w.removeNote}</ConfirmDialog>}
    </Section>
  );
}
