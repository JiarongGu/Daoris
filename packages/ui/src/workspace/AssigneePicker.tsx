import { useEffect, useId, useRef, useState } from "react";
import type { KeyboardEvent } from "react";
import { Icon } from "../foundation/icon.tsx";
import { Button } from "../foundation/button.tsx";
import type { Person, Size } from "./types.ts";
import { useControlled } from "./internal/hooks.ts";
import { cx, isComposing } from "./internal/util.ts";
import { Floating } from "./internal/Floating.tsx";
import { Avatar, AvatarStack, PersonLine } from "./People.tsx";
import "./styles/base.css";
import { SkeletonRows } from "../foundation/loading.tsx";
import { Callout } from "../foundation/feedback.tsx";
import "./styles/people.css";

export interface AssigneeOption extends Person {
  /** 推荐理由，例如「上次负责同类工作」。有理由的排在最前。 */
  suggested?: string;
  /** 手头工作量的简短说明，例如「3 项进行中」。 */
  load?: string;
  /** 不能选的原因；写了就不可选。 */
  unavailable?: string;
}

export function matchPerson(person: Person, query: string): boolean {
  const needle = query.trim().toLowerCase();
  if (!needle) return true;
  return [person.name, person.role ?? "", ...(person.keywords ?? [])].some((text) => text.toLowerCase().includes(needle));
}

export interface PeoplePaletteProps {
  options: readonly AssigneeOption[];
  selected: readonly string[];
  onSelectedChange: (ids: string[]) => void;
  multiple?: boolean;
  /** 多选上限。 */
  max?: number;
  currentUserId?: string;
  /** 单选选定、或按下「完成」时调用。 */
  onDone?: () => void;
  /** 远程搜索。给了它，筛选就由外面负责。 */
  onSearch?: (query: string) => void;
  loading?: boolean;
  error?: string;
  onRetry?: () => void;
  placeholder?: string;
  label?: string;
  emptyText?: string;
}

/** 可搜索的人员列表。可以单独放在侧栏或对话框里，AssigneePicker 和 Participants 用的也是它。 */
export function PeoplePalette({
  options, selected, onSelectedChange, multiple = false, max, currentUserId, onDone, onSearch,
  loading = false, error, onRetry, placeholder = "搜索名字或职责", label = "人员", emptyText = "没有匹配的人",
}: PeoplePaletteProps) {
  const id = useId();
  const input = useRef<HTMLInputElement>(null);
  const list = useRef<HTMLDivElement>(null);
  const [query, setQuery] = useState("");
  const [active, setActive] = useState(0);

  const matched = onSearch ? options : options.filter((person) => matchPerson(person, query));
  const rows = [...matched.filter((person) => person.suggested), ...matched.filter((person) => !person.suggested)];
  const split = rows.findIndex((person) => !person.suggested);
  const at = Math.min(active, rows.length - 1);
  const full = multiple && max !== undefined && selected.length >= max;
  const me = options.find((person) => person.id === currentUserId);

  useEffect(() => input.current?.focus(), []);
  useEffect(() => {
    list.current?.querySelector('[data-active="true"]')?.scrollIntoView({ block: "nearest" });
  }, [at, query]);

  const reasonAgainst = (person: AssigneeOption) =>
    selected.includes(person.id) ? undefined : person.unavailable ?? (full ? `最多选 ${max} 人` : undefined);

  const pick = (person: AssigneeOption) => {
    if (reasonAgainst(person)) return;
    if (!multiple) {
      onSelectedChange([person.id]);
      onDone?.();
      return;
    }
    onSelectedChange(selected.includes(person.id) ? selected.filter((item) => item !== person.id) : [...selected, person.id]);
  };

  const onKey = (event: KeyboardEvent<HTMLInputElement>) => {
    if (isComposing(event)) return;
    if (event.key === "ArrowDown") setActive(rows.length ? (at + 1) % rows.length : 0);
    else if (event.key === "ArrowUp") setActive(rows.length ? (at - 1 + rows.length) % rows.length : 0);
    else if (event.key === "Enter") {
      const person = rows[at];
      if (person && !loading) pick(person);
    } else if (event.key === "Backspace" && query === "" && multiple && selected.length > 0) {
      onSelectedChange(selected.slice(0, -1));
    } else return;
    event.preventDefault();
  };

  return (
    <div className="du-workspace-palette">
      <div className="du-workspace-palette-search">
        <Icon name="search" size="sm" />
        <input
          ref={input}
          type="text"
          role="combobox"
          aria-expanded="true"
          aria-controls={`${id}-list`}
          aria-autocomplete="list"
          aria-activedescendant={rows[at] ? `${id}-${at}` : undefined}
          aria-label={`搜索${label}`}
          placeholder={placeholder}
          autoComplete="off"
          spellCheck={false}
          value={query}
          onChange={(event) => {
            setQuery(event.target.value);
            setActive(0);
            onSearch?.(event.target.value);
          }}
          onKeyDown={onKey}
        />
      </div>
      {error ? <Callout size="sm" tone="danger" live onRetry={onRetry}>{error}</Callout> : loading ? <SkeletonRows rows={4} label="正在查找" /> : (
        <div ref={list} id={`${id}-list`} role="listbox" aria-label={label} aria-multiselectable={multiple || undefined} className="du-workspace-palette-list">
          {rows.length === 0 && <p className="du-workspace-palette-empty">{query ? `${emptyText}：「${query}」` : emptyText}</p>}
          {rows.map((person, index) => {
            const chosen = selected.includes(person.id);
            const against = reasonAgainst(person);
            return (
              <div key={person.id} role="presentation">
                {index === 0 && person.suggested && <div className="du-workspace-palette-heading" role="presentation">推荐</div>}
                {index === split && index > 0 && <div className="du-workspace-palette-heading" role="presentation">其他人</div>}
                <div
                  id={`${id}-${index}`}
                  role="option"
                  aria-selected={chosen}
                  aria-disabled={against ? true : undefined}
                  data-active={index === at}
                  className="du-workspace-palette-row"
                  onPointerMove={() => index !== at && setActive(index)}
                  onMouseDown={(event) => event.preventDefault()}
                  onClick={() => pick(person)}
                >
                  <PersonLine
                    person={person}
                    size="sm"
                    tag={person.id === currentUserId ? "你" : undefined}
                    note={against ?? person.suggested ?? person.role}
                  />
                  {person.load && !against && <span className="du-workspace-palette-load">{person.load}</span>}
                  <span className="du-workspace-palette-check">{chosen && <Icon name="check" size="sm" />}</span>
                </div>
              </div>
            );
          })}
        </div>
      )}
      {(multiple || selected.length > 0 || (me && !selected.includes(me.id))) && (
        <div className="du-workspace-palette-foot">
          {me && !selected.includes(me.id) && !reasonAgainst(me) && <Button size="sm" variant="ghost" onClick={() => pick(me)}>交给我</Button>}
          {selected.length > 0 && (
            <Button size="sm" variant="ghost" onClick={() => {
                onSelectedChange([]);
                if (!multiple) onDone?.();
                else input.current?.focus();
              }}>
              清除
            </Button>
          )}
          {multiple && (
            <span className="du-workspace-palette-count">
              {max !== undefined ? `${selected.length}/${max}` : `已选 ${selected.length}`}
            </span>
          )}
          {multiple && onDone && <Button size="sm" variant="solid" onClick={onDone}>完成</Button>}
        </div>
      )}
    </div>
  );
}

export interface AssigneePickerProps {
  options: readonly AssigneeOption[];
  value?: readonly string[];
  defaultValue?: readonly string[];
  onChange?: (ids: string[]) => void;
  multiple?: boolean;
  max?: number;
  currentUserId?: string;
  /** 已指派但不在当前候选里的人（远程搜索时常见），用来显示名字。 */
  people?: readonly Person[];
  label?: string;
  placeholder?: string;
  /** field 是整行字段，chip 是紧凑按钮，avatar 只露头像。 */
  appearance?: "field" | "chip" | "avatar";
  size?: Size;
  disabled?: boolean;
  readOnly?: boolean;
  invalid?: boolean;
  onSearch?: (query: string) => void;
  loading?: boolean;
  error?: string;
  onRetry?: () => void;
}

const NONE: readonly string[] = [];

export function AssigneePicker({
  options, value, defaultValue = NONE, onChange, multiple = false, max, currentUserId, people = [],
  label = "负责人", placeholder = "未指派", appearance = "field", size = "md", disabled = false, readOnly = false, invalid = false,
  onSearch, loading, error, onRetry,
}: AssigneePickerProps) {
  const trigger = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const [selected, setSelected] = useControlled<readonly string[]>(value, defaultValue, (next) => onChange?.([...next]));
  const chosen = selected.flatMap((id) => options.find((person) => person.id === id) ?? people.find((person) => person.id === id) ?? []);
  const names = chosen.map((person) => person.name).join("、");
  const first = chosen[0];
  const avatarSize = size === "lg" ? "md" : size === "sm" ? "xs" : "sm";

  const face = chosen.length === 0
    ? <span className="du-workspace-unassigned"><Icon name="personAdd" size="sm" /></span>
    : chosen.length === 1 && first
      ? <Avatar person={first} size={avatarSize} decorative />
      : <span aria-hidden="true" className="du-foundation-avatars">{chosen.slice(0, 3).map((person) => <Avatar key={person.id} person={person} size={avatarSize} decorative />)}</span>;
  const text = chosen.length === 0
    ? <span className="du-workspace-placeholder">{placeholder}</span>
    : <span className="du-workspace-clip">{chosen.length > 2 ? `${first?.name ?? ""} 等 ${chosen.length} 人` : names}</span>;

  if (readOnly) {
    if (appearance === "avatar") return chosen.length > 0 ? <AvatarStack people={chosen} max={3} size={avatarSize} label={label} /> : null;
    return <span className="du-workspace-assignee" data-appearance="static" data-size={size}><span className="du-foundation-hidden">{label}：</span>{face}{text}</span>;
  }

  const close = () => {
    setOpen(false);
    trigger.current?.focus();
  };

  return (
    <>
      <button
        ref={trigger}
        type="button"
        className={cx("du-workspace-root", "du-workspace-assignee")}
        data-appearance={appearance}
        data-size={size}
        data-invalid={invalid || undefined}
        aria-haspopup="dialog"
        aria-expanded={open}
        aria-label={`${label}：${names || placeholder}`}
        title={appearance === "avatar" ? `${label}：${names || placeholder}` : undefined}
        disabled={disabled}
        onClick={() => setOpen(!open)}
        onKeyDown={(event) => {
          if (event.key !== "ArrowDown" || open) return;
          event.preventDefault();
          event.stopPropagation();
          setOpen(true);
        }}
      >
        {face}
        {appearance !== "avatar" && text}
        {appearance === "field" && <Icon name="chevronDown" size="sm" className="du-workspace-assignee-arrow" />}
      </button>
      <Floating
        open={open}
        anchor={trigger}
        role="dialog"
        label={`选择${label}`}
        matchWidth={appearance === "field"}
        className="du-workspace-palette-pop"
        onClose={(reason) => (reason === "escape" ? close() : setOpen(false))}
      >
        <PeoplePalette
          options={options}
          selected={selected}
          onSelectedChange={setSelected}
          multiple={multiple}
          max={max}
          currentUserId={currentUserId}
          label={label}
          onDone={close}
          onSearch={onSearch}
          loading={loading}
          error={error}
          onRetry={onRetry}
        />
      </Floating>
    </>
  );
}
