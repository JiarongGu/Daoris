import { Avatar, type AvatarSize } from "../../foundation/avatar.tsx";
import { useMemo, useRef, useState, type ReactNode } from "react";
import { AvatarGroup } from "../../foundation/avatar.tsx";
import { Empty } from "../../foundation/empty.tsx";
import { Badge } from "../../foundation/status.tsx";
import { Button, IconButton } from "../../foundation/button.tsx";
import { useControlled } from "../../foundation/hooks.ts";
import { Icon, type IconName } from "../../foundation/icon.tsx";
import { cx, hueOf } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { useTask } from "../core/hooks.ts";
import { matches } from "../core/text.ts";
import { toTime } from "../core/time.ts";
import type { Awaitable, LoadStatus, RootProps } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorMark, Load, Meta } from "../parts/basics.tsx";
import type { Project } from "./types.ts";
import "../parts/parts.css";
import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { ChoiceMenu, MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Segments } from "../../foundation/segments.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { ConfirmDialog } from "../../navigation/overlay/Dialog.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import { Highlight } from "../../foundation/text.tsx";
import "./projects.css";

export type ProjectTab = "active" | "pinned" | "shared" | "archived";
export type ProjectSort = "recent" | "name" | "created";
export type ProjectView = "grid" | "list";

export interface ProjectActions {
  onOpen?: (project: Project) => void;
  onEdit?: (project: Project) => void;
  onPin?: (project: Project, pinned: boolean) => Awaitable;
  onArchive?: (project: Project, archived: boolean) => Awaitable;
  onDuplicate?: (project: Project) => Awaitable;
  /** 组件会先请人照着输入项目名。 */
  onDelete?: (project: Project) => Awaitable;
}

/* 菜单只列宿主接了的操作，只能使用的人看不到修改。 */
function useProjectMenu(project: Project, actions: ProjectActions, run: (action: () => Awaitable<unknown>) => void, askDelete: () => void): MenuEntryList {
  const { project: w } = useContextWords();
  const owner = (project.role ?? "owner") === "owner";
  const editor = project.role !== "viewer";
  return [
    actions.onPin && { id: "pin", label: project.pinned ? w.unpin : w.pin, icon: "pin", onSelect: () => run(() => actions.onPin!(project, !project.pinned)) },
    editor && actions.onEdit && { id: "edit", label: w.edit, icon: "edit", onSelect: () => actions.onEdit!(project) },
    actions.onDuplicate && { id: "copy", label: w.duplicate, icon: "copy", onSelect: () => run(() => actions.onDuplicate!(project)) },
    owner && actions.onArchive && { id: "archive", label: project.archived ? w.unarchive : w.archive, icon: "archive", onSelect: () => run(() => actions.onArchive!(project, !project.archived)) },
    owner && actions.onDelete && { type: "separator" },
    owner && actions.onDelete && { id: "delete", label: w.remove, icon: "trash", danger: true, onSelect: askDelete },
  ];
}

export function ProjectMark({ project, size = "md" }: { project: Pick<Project, "id" | "name" | "hue">; size?: AvatarSize }) {
  return <Avatar decorative shape="square" name={project.name} hue={project.hue ?? hueOf(project.id)} size={size} />;
}

export interface ProjectCardProps extends RootProps, ProjectActions {
  project: Project;
  view?: ProjectView;
  /** 命中的字会标出来。 */
  query?: string;
  current?: boolean;
}

/** 一个项目。整张卡可点；菜单只列出宿主接了回调的操作。 */
export function ProjectCard({ project, view = "grid", query, current, className, id, ...actions }: ProjectCardProps) {
  const { project: w, common } = useContextWords();
  const [asking, setAsking] = useState(false);
  const task = useTask();
  const menu = useProjectMenu(project, actions, (action) => void task.run(action), () => setAsking(true));
  const counts = project.counts ?? {};
  const facts: [IconName, number | undefined, (count: number) => string][] = [
    ["chats", counts.conversations, w.conversations], ["book", counts.knowledge, w.knowledge], ["bookmark", counts.memories, w.memories], ["branch", counts.repositories, w.repositories],
  ];
  return (
    <article id={id} className={cx("du-context", "du-context-project", "du-context-hit", className)} data-view={view} data-current={current || undefined}>
      <ProjectMark project={project} />
      <div className="du-context-project-main">
        <h3>
          {actions.onOpen
            ? <button type="button" className="du-context-cover" aria-current={current || undefined} onClick={() => actions.onOpen!(project)}><Highlight query={query}>{project.name}</Highlight></button>
            : <Highlight query={query}>{project.name}</Highlight>}
          {project.pinned && <Icon name="pin" size="sm" label={w.pinnedTab} />}
        </h3>
        {project.description && <p><Highlight query={query}>{project.description}</Highlight></p>}
      </div>
      <Meta className="du-context-project-facts">
        {project.running ? <Badge tone="accent" icon={<i className="du-context-pulse" />}>{w.running(project.running)}</Badge> : null}
        {facts.map(([icon, count, say]) => count ? <span key={icon} title={say(count)} className="du-context-num"><Icon name={icon} size="sm" />{view === "grid" ? count : say(count)}<span className="du-foundation-hidden">{view === "grid" ? say(count) : ""}</span></span> : null)}
        {project.updatedAt !== undefined && <Timestamp at={project.updatedAt} />}
      </Meta>
      {project.members && project.members.length > 1 && (
        <AvatarGroup className="du-context-faces" label={w.members(project.members.length)} role="img" title={project.members.map((member) => member.name).join("、")} max={3} size="xs">
          {project.members.map((member) => <ActorMark key={member.id} actor={member} size="xs" />)}
        </AvatarGroup>
      )}
      <div className="du-context-over du-context-project-menu"><MenuButton label={`${project.name}，${common.more}`} entries={menu} busy={task.pending} /></div>
      {task.error && <div className="du-context-over du-context-project-error"><Callout size="sm" tone="danger" live>{task.error}</Callout></div>}
      {asking && (
        <ConfirmDialog open title={w.removeAsk(project.name)} confirmLabel={w.remove} tone="danger" word={project.name} onOpenChange={() => setAsking(false)} onConfirm={() => actions.onDelete?.(project)}>
          {w.removeNote}
        </ConfirmDialog>
      )}
    </article>
  );
}

export interface ProjectLibraryProps extends RootProps, ProjectActions {
  projects: readonly Project[];
  status?: LoadStatus;
  error?: string;
  onRetry?: () => void;
  onCreate?: () => void;
  currentId?: string;
  view?: ProjectView;
  defaultView?: ProjectView;
  onViewChange?: (view: ProjectView) => void;
  sort?: ProjectSort;
  defaultSort?: ProjectSort;
  onSortChange?: (sort: ProjectSort) => void;
  /** 标题栏右侧追加的内容。 */
  actions?: ReactNode;
}

/** 项目库：搜索、范围、排序、卡片与列表两种摆法。置顶的总在前面。 */
export function ProjectLibrary({
  projects, status = "ready", error, onRetry, onCreate, currentId, view, defaultView = "grid", onViewChange, sort, defaultSort = "recent", onSortChange, actions, className, id, ...handlers
}: ProjectLibraryProps) {
  const { project: w, common } = useContextWords();
  const { locale } = useWords();
  const [look, setLook] = useControlled(view, defaultView, onViewChange);
  const [order, setOrder] = useControlled(sort, defaultSort, onSortChange);
  const [tab, setTab] = useState<ProjectTab>("active");
  const [query, setQuery] = useState("");
  const list = useRef<HTMLDivElement>(null);

  const inTab = (project: Project, which: ProjectTab) =>
    which === "archived" ? Boolean(project.archived) : !project.archived && (which === "active" || (which === "pinned" ? Boolean(project.pinned) : Boolean(project.shared)));
  const shown = useMemo(() => {
    const names = new Intl.Collator(locale, { numeric: true });
    return projects.filter((project) => inTab(project, tab) && matches(query, project.name, project.description)).sort((a, b) =>
      Number(b.pinned ?? false) - Number(a.pinned ?? false)
      || (order === "name" ? names.compare(a.name, b.name) : order === "created" ? toTime(b.createdAt) - toTime(a.createdAt) : toTime(b.updatedAt) - toTime(a.updatedAt)));
  }, [projects, tab, query, order, locale]);

  const none = { active: w.empty, pinned: w.emptyPinned, shared: w.emptyShared, archived: w.emptyArchived }[tab];
  return (
    <section id={id} aria-label={w.library} className={cx("du-context", "du-context-section", className)}>
      <header className="du-context-section-head">
        <div className="du-context-grow"><h2>{w.library}</h2><p>{w.libraryHint}</p></div>
        <div className="du-context-actions">{actions}{onCreate && <Button variant="solid" icon="plus" onClick={onCreate}>{w.create}</Button>}</div>
      </header>
      <div className="du-context-toolbar">
        <SearchField label={w.search} value={query} onChange={setQuery} onKeyDown={(event) => { if (event.key !== "ArrowDown") return; event.preventDefault(); list.current?.querySelector<HTMLElement>(".du-context-cover")?.focus(); }} />
        <Segments label={w.tabs} value={tab} onChange={setTab} options={([["active", common.all], ["pinned", w.pinnedTab], ["shared", w.shared], ["archived", w.archived]] as const).map(([value, label]) => ({ value, label, count: projects.filter((project) => inTab(project, value)).length || undefined }))} />
        <ChoiceMenu label={common.sort} value={order} onChange={setOrder} size="md" options={(["recent", "name", "created"] as const).map((value) => ({ value, label: w.sort[value] }))} align="end" />
        <Segments label={common.view} value={look} onChange={setLook} iconOnly options={[{ value: "grid", label: common.grid, icon: "grid" }, { value: "list", label: common.list, icon: "list" }]} />
      </div>
      <Load status={status} filled={projects.length > 0} error={error} onRetry={onRetry}>
        {shown.length > 0 ? (
          <div ref={list} role="list" className={look === "grid" ? "du-context-project-grid" : "du-context-lines"}>
            {shown.map((project) => <div role="listitem" key={project.id}><ProjectCard {...handlers} project={project} view={look} query={query} current={project.id === currentId} /></div>)}
          </div>
        ) : query
          ? <Empty art={<Icon name="search" size="xl" />} title={common.nothingFound(query)} description={common.tryOther} actions={<Button size="sm" onClick={() => setQuery("")}>{common.clearSearch}</Button>} />
          : <Empty art={<Icon name={tab === "archived" ? "archive" : "folder"} size="xl" />} title={none} description={tab === "active" && w.emptyHint} actions={tab === "active" && onCreate && <Button size="sm" icon="plus" onClick={onCreate}>{w.create}</Button>} />}
      </Load>
    </section>
  );
}

export interface ProjectHeaderProps extends RootProps, Omit<ProjectActions, "onOpen" | "onEdit"> {
  project: Project;
  onBack?: () => void;
  /** 就地改名或改目标。 */
  onChange?: (change: { name?: string; description?: string }) => Awaitable;
  onManageAccess?: () => void;
  children?: ReactNode;
}

/** 项目页的开头。名字和目标点一下就能改，回车保存，Esc 放弃。 */
export function ProjectHeader({ project, onBack, onChange, onManageAccess, children, className, id, ...actions }: ProjectHeaderProps) {
  const { project: w, common } = useContextWords();
  const [editing, setEditing] = useState<"name" | "description">();
  const [draft, setDraft] = useState("");
  const [asking, setAsking] = useState(false);
  const task = useTask();
  const canEdit = Boolean(onChange) && project.role !== "viewer";
  const start = (field: "name" | "description") => { setDraft(project[field] ?? ""); setEditing(field); task.clear(); };
  const save = () => {
    if (!editing || task.pending) return;
    const next = draft.trim();
    if (next === (project[editing] ?? "") || (editing === "name" && !next)) { setEditing(undefined); return; }
    void task.run(() => onChange?.({ [editing]: next })).then((done) => { if (done) setEditing(undefined); });
  };
  const field = (kind: "name" | "description", label: string) => (
    <input autoFocus className={cx("du-context-inline", kind === "name" && "du-context-inline-title")} aria-label={label} value={draft} readOnly={task.pending} aria-busy={task.pending || undefined}
      onFocus={(event) => event.target.select()} onChange={(event) => setDraft(event.target.value)} onBlur={save}
      onKeyDown={(event) => {
        if (event.nativeEvent.isComposing) return;
        if (event.key === "Enter") save();
        if (event.key === "Escape") { event.stopPropagation(); setEditing(undefined); task.clear(); }
      }} />
  );
  const menu = useProjectMenu(project, actions, (action) => void task.run(action), () => setAsking(true));
  return (
    <header id={id} className={cx("du-context", "du-context-project-header", className)}>
      {onBack && <Button size="sm" variant="ghost" icon="arrowLeft" onClick={onBack} className="du-context-project-back">{w.back}</Button>}
      <div className="du-context-project-title">
        <ProjectMark project={project} size="lg" />
        <div className="du-context-grow">
          {editing === "name" ? field("name", w.name) : (
            <h1>{canEdit ? <button type="button" className="du-context-editable" title={w.rename} onClick={() => start("name")}>{project.name}<Icon name="edit" size="sm" /></button> : project.name}</h1>
          )}
          {editing === "description" ? field("description", w.goal) : (
            canEdit
              ? <button type="button" className={cx("du-context-editable", "du-context-note", !project.description && "du-context-faint")} onClick={() => start("description")}>{project.description || w.addGoal}<Icon name="edit" size="sm" /></button>
              : project.description && <p className="du-context-note">{project.description}</p>
          )}
        </div>
        <div className="du-context-actions">
          {onManageAccess && (
            <Button size="sm" variant="ghost" onClick={onManageAccess} icon={project.shared ? "people" : "lock"}>{project.shared ? w.members(project.members?.length ?? 1) : w.private}</Button>
          )}
          {actions.onPin && <IconButton size="sm" label={project.pinned ? w.unpin : w.pin} icon="pin" pressed={Boolean(project.pinned)} action={() => task.run(() => actions.onPin!(project, !project.pinned))} />}
          <MenuButton label={common.more} entries={menu.filter((entry) => !(entry && typeof entry === "object" && "id" in entry && entry.id === "pin"))} />
          {children}
        </div>
      </div>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {asking && <ConfirmDialog open title={w.removeAsk(project.name)} confirmLabel={w.remove} tone="danger" word={project.name} onOpenChange={() => setAsking(false)} onConfirm={() => actions.onDelete?.(project)}>{w.removeNote}</ConfirmDialog>}
    </header>
  );
}
