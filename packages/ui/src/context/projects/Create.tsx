import { useMemo, useRef, useState } from "react";
import { Button } from "../../foundation/Button.tsx";
import { useRoving } from "../../foundation/hooks.ts";
import { Icon, type IconSource } from "../../foundation/Icon.tsx";
import { cx, hueOf, isComposing, type RootProps } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import { matches } from "../core/text.ts";
import { toTime } from "../core/time.ts";
import type { Awaitable, Hue } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { hueStyle } from "../parts/Basics.tsx";
import { Floating } from "../parts/Floating.tsx";
import { ProjectMark } from "./Library.tsx";
import type { Project } from "./types.ts";
import "../parts/parts.css";
import { RadioGroup } from "../../forms/choice/Choice.tsx";
import { Dialog } from "../../navigation/overlay/Dialog.tsx";
import { Area, Input } from "../../foundation/Input.tsx";
import { Field } from "../../forms/field/Field.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { Highlight } from "../../foundation/Text.tsx";
import "./projects.css";

export interface ProjectStart { id: string; label: string; description?: string; icon?: IconSource; blocked?: string }
export interface ProjectDraft { name: string; description: string; hue: Hue; start?: string }

export interface ProjectDialogProps {
  /** 给了就是编辑，不给就是新建。 */
  project?: Project;
  /** 新建时可选的起点：空白、文件夹、仓库、模板。由宿主决定有哪些。 */
  starts?: readonly ProjectStart[];
  /** 名字能不能用。返回 false 会提示重名，但不拦着。 */
  isNameFree?: (name: string) => boolean;
  onSubmit: (draft: ProjectDraft) => Awaitable;
  onClose: () => void;
}

/** 新建或编辑项目。只有名字必填；提交失败时留住写好的内容。 */
export function ProjectDialog({ project, starts, isNameFree, onSubmit, onClose }: ProjectDialogProps) {
  const { project: w, common } = useContextWords();
  const [name, setName] = useState(project?.name ?? "");
  const [description, setDescription] = useState(project?.description ?? "");
  const [picked, setHue] = useState<Hue | undefined>(project?.hue);
  const [start, setStart] = useState(starts?.[0]?.id);
  const [tried, setTried] = useState(false);
  const task = useTask();
  const hue = picked ?? (hueOf(project?.id ?? (name.trim() || "new")) as Hue);
  const roving = useRoving({ selector: "[role='radio']", onMove: (node) => setHue(Number(node.dataset.value) as Hue) });
  const taken = Boolean(name.trim()) && name.trim() !== project?.name && isNameFree?.(name.trim()) === false;
  const dirty = name !== (project?.name ?? "") || description !== (project?.description ?? "") || picked !== project?.hue;
  const submit = () => {
    setTried(true);
    if (!name.trim()) return;
    void task.run(() => onSubmit({ name: name.trim(), description: description.trim(), hue, ...(project || !start ? {} : { start }) })).then((done) => { if (done) onClose(); });
  };
  return (
    <Dialog open className="du-context" title={project ? w.edit : w.create} onOpenChange={onClose} dirty={dirty} busy={task.pending} error={task.error} onSubmit={submit}
      footer={<><Button onClick={onClose} disabled={task.pending}>{common.cancel}</Button><Button type="submit" variant="solid" busy={task.pending}>{project ? w.saveIt : w.createIt}</Button></>}>
      <div className="du-context-stack du-context-stack-loose">
        <Field label={w.name} error={tried && !name.trim() && common.required} help={taken ? w.nameTaken : undefined}>
          {(field) => (
            <div className="du-context-row">
              <ProjectMark project={{ id: project?.id ?? "new", name: name || "·", hue }} />
              <Input {...field} data-autofocus="" autoFocus maxLength={80} placeholder={w.namePlaceholder} value={name} onChange={setName} />
            </div>
          )}
        </Field>
        <Field label={w.goal} optional>{(field) => <Area {...field} minRows={3} maxRows={8} placeholder={w.goalPlaceholder} value={description} onChange={setDescription} />}</Field>
        <div className="du-context-field">
          <div className="du-context-field-top"><span>{w.color}</span></div>
          <div role="radiogroup" aria-label={w.color} className="du-context-hues" onKeyDown={roving}>
            {([1, 2, 3, 4, 5, 6, 7, 8] as const).map((each) => <button key={each} type="button" role="radio" aria-checked={each === hue} aria-label={w.colorName(each)} tabIndex={each === hue ? 0 : -1} data-value={each} style={hueStyle(each)} onClick={() => setHue(each)}><Icon name="check" size="sm" /></button>)}
          </div>
        </div>
        {!project && starts && starts.length > 0 && (
          <div className="du-context-field du-context-section">
            <div className="du-context-field-top"><span>{w.start}</span></div>
            <RadioGroup layout="cards" size="sm" aria-label={w.start} value={start} onChange={setStart} columns={2} options={starts.map((each) => ({ value: each.id, label: each.label, description: each.description, icon: each.icon, disabledReason: each.blocked }))} />
          </div>
        )}
      </div>
    </Dialog>
  );
}

export interface ProjectPickerProps extends RootProps<HTMLSpanElement> {
  /** 给外面的标签指过来。 */
  id?: string;
  projects: readonly Project[];
  value: string | undefined;
  /** undefined 是不放进任何项目。 */
  onChange: (projectId: string | undefined) => Awaitable;
  onCreate?: (name: string) => void;
  /** 能不能不选项目。 */
  allowNone?: boolean;
  disabled?: boolean;
}

/** 给一次对话选项目。打开就能打字找；方向键选，回车定。 */
export function ProjectPicker({ projects, value, onChange, onCreate, allowNone = true, disabled, className, id, style, ref }: ProjectPickerProps) {
  const { project: w, common } = useContextWords();
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const [at, setAt] = useState(0);
  const anchor = useRef<HTMLButtonElement>(null);
  const task = useTask();
  const now = projects.find((project) => project.id === value);
  const shown = useMemo(() => projects.filter((project) => !project.archived && matches(query, project.name, project.description))
    .sort((a, b) => Number(b.pinned ?? false) - Number(a.pinned ?? false) || toTime(b.updatedAt) - toTime(a.updatedAt)), [projects, query]);
  const rows: ({ kind: "project"; project: Project } | { kind: "none" } | { kind: "create"; name: string })[] = [
    ...(allowNone && !query ? [{ kind: "none" as const }] : []),
    ...shown.map((project) => ({ kind: "project" as const, project })),
    ...(onCreate ? [{ kind: "create" as const, name: query.trim() }] : []),
  ];
  const active = Math.min(at, rows.length - 1);
  const list = `${id ?? "du-context-picker"}-list`;
  const close = () => { setOpen(false); setQuery(""); };
  const choose = (row: (typeof rows)[number] | undefined) => {
    if (!row) return;
    close();
    if (row.kind === "create") onCreate?.(row.name);
    else {
      const next = row.kind === "project" ? row.project.id : undefined;
      if (next !== value) void task.run(() => onChange(next));
    }
  };
  return (
    <span style={style} ref={ref} id={id} className={cx("du-context", className)}>
      <Button ref={anchor} size="sm" variant="ghost" icon={now ? <ProjectMark project={now} size="xs" /> : "folder"} end="chevronDown" disabled={disabled} busy={task.pending} aria-haspopup="dialog" aria-expanded={open}
        aria-label={`${w.current}：${now?.name ?? w.none}`} onClick={() => { setOpen(!open); setAt(Math.max(0, rows.findIndex((row) => row.kind === "project" ? row.project.id === value : row.kind === "none" && !value))); }}>
        {now?.name ?? w.none}
      </Button>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {open && (
        <Floating anchor={anchor} label={w.pick} onClose={close} className="du-context-picker">
          <div onKeyDown={(event) => {
            if (isComposing(event)) return;
            const step = event.key === "ArrowDown" ? 1 : event.key === "ArrowUp" ? -1 : 0;
            if (step) { event.preventDefault(); setAt((active + step + rows.length) % rows.length); }
            else if (event.key === "Enter") { event.preventDefault(); choose(rows[active]); }
          }}>
            <div className="du-foundation-field">
              <Icon name="search" size="md" />
              <input data-autofocus="" role="combobox" aria-expanded="true" aria-controls={list} aria-activedescendant={rows.length ? `${list}-${active}` : undefined} aria-label={w.search} placeholder={w.search} autoComplete="off" spellCheck={false} value={query} onChange={(event) => { setQuery(event.target.value); setAt(0); }} />
            </div>
            <div role="listbox" id={list} aria-label={w.library} className="du-context-picker-list">
              {rows.map((row, index) => {
                const selected = row.kind === "project" ? row.project.id === value : row.kind === "none" && !value;
                return (
                  <div key={row.kind === "project" ? row.project.id : row.kind} role="option" id={`${list}-${index}`} aria-selected={selected} data-active={index === active || undefined} className="du-context-picker-row"
                    ref={(node) => { if (index === active) node?.scrollIntoView({ block: "nearest" }); }} onPointerMove={() => { if (index !== active) setAt(index); }} onClick={() => choose(row)}>
                    {row.kind === "project" ? <ProjectMark project={row.project} size="sm" /> : <span className="du-context-picker-icon"><Icon name={row.kind === "create" ? "plus" : "chat"} size="md" /></span>}
                    <span className="du-context-grow">
                      <span className="du-context-clip du-context-block">{row.kind === "project" ? <Highlight query={query}>{row.project.name}</Highlight> : row.kind === "create" ? (row.name ? `${w.create}“${row.name}”` : w.create) : w.none}</span>
                      {row.kind === "none" && <small className="du-context-faint">{w.noneHint}</small>}
                    </span>
                    {selected && <Icon name="check" size="md" />}
                  </div>
                );
              })}
              {shown.length === 0 && query && <p className="du-context-note du-context-pad">{common.nothingFound(query)}</p>}
            </div>
          </div>
        </Floating>
      )}
    </span>
  );
}
