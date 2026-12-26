import type { RootProps } from "../foundation/utils.ts";
import { useWords } from "../foundation/words.tsx";
import { useWorkspaceWords } from "./words.ts";
import { useRef, useState } from "react";
import { Icon } from "../foundation/Icon.tsx";
import { Button } from "../foundation/Button.tsx";
import type { Person, Size } from "./types.ts";
import { useControlled } from "./internal/hooks.ts";
import { cx } from "./internal/util.ts";
import { Floating } from "./internal/Floating.tsx";
import { PersonAvatar, AvatarStack } from "./People.tsx";
import "./styles/base.css";
import { OptionList, type OptionItem } from "../prompt/core/Options.tsx";
import { Callout } from "../foundation/Feedback.tsx";
import "../foundation/input.css";
import "./styles/people.css";

export interface AssigneeOption extends Person {
  /** 推荐理由，例如「上次负责同类工作」。有理由的排在最前。 */
  suggested?: string;
  /** 手头工作量的简短说明，例如「3 项进行中」。 */
  load?: string;
  /** 不能选的原因；写了就不可选。 */
  unavailable?: string;
}

export interface PeoplePaletteProps extends RootProps {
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
  empty?: string;
}

/** 可搜索的人员列表。可以单独放在侧栏或对话框里，AssigneePicker 和 Participants 用的也是它。 */
export function PeoplePalette({
  options, selected, onSelectedChange, multiple = false, max, currentUserId, onDone, onSearch,
  loading = false, error, onRetry, placeholder: ownPlaceholder, label: ownLabel, empty: ownEmptyText, className, style, ref,
}: PeoplePaletteProps) {
  const w = useWorkspaceWords();
  const placeholder = ownPlaceholder ?? w.findPerson;
  const label = ownLabel ?? w.people;
  const emptyText = ownEmptyText ?? w.noPerson;
  const full = multiple && max !== undefined && selected.length >= max, me = options.find((person) => person.id === currentUserId), split = options.some((person) => person.suggested);
  const against = (person: AssigneeOption) => selected.includes(person.id) ? undefined : person.unavailable ?? (full ? w.chooseUpToPeople(max) : undefined);
  const pick = (id: string) => {
    if (!multiple) { onSelectedChange([id]); onDone?.(); }
    else onSelectedChange(selected.includes(id) ? selected.filter((one) => one !== id) : [...selected, id]);
  };
  const items = [...options].sort((a, b) => Number(!!b.suggested) - Number(!!a.suggested)).map((person): OptionItem => ({
    id: person.id, label: person.name, icon: <PersonAvatar person={person} size="md" decorative />, tags: person.id === currentUserId ? [w.you] : undefined, group: split ? person.suggested ? w.suggested : w.others : undefined,
    description: person.suggested ?? person.role, end: person.load, unavailable: against(person), keywords: [person.role, ...(person.keywords ?? [])].filter((word): word is string => !!word),
  }));
  return (
    <OptionList style={style} ref={ref} className={className} label={label} items={items} value={selected} multiple={multiple} onSelect={pick} search={placeholder} filter={!onSearch} onQueryChange={onSearch} busy={loading} empty={emptyText}
      header={error && <Callout size="sm" tone="danger" live onRetry={onRetry} className="du-workspace-palette-problem">{error}</Callout>}
      footer={(multiple || selected.length > 0 || me && !selected.includes(me.id)) && <div className="du-workspace-palette-foot">
        {me && !selected.includes(me.id) && !against(me) && <Button size="sm" variant="ghost" onClick={() => pick(me.id)}>{w.giveToMe}</Button>}
        {selected.length > 0 && <Button size="sm" variant="ghost" onClick={() => { onSelectedChange([]); if (!multiple) onDone?.(); }}>{w.clear}</Button>}
        {multiple && <span className="du-workspace-palette-count">{max !== undefined ? `${selected.length}/${max}` : w.chosen(selected.length)}</span>}
        {multiple && onDone && <Button size="sm" variant="solid" onClick={onDone}>{w.done}</Button>}
      </div>} />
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
  variant?: "field" | "chip" | "avatar";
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
  label: ownLabel, placeholder: ownPlaceholder, variant = "field", size = "md", disabled = false, readOnly = false, invalid = false,
  onSearch, loading, error, onRetry,
}: AssigneePickerProps) {
  const { list: listed } = useWords();
  const w = useWorkspaceWords();
  const label = ownLabel ?? w.assignee;
  const placeholder = ownPlaceholder ?? w.unassigned;
  const trigger = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const [selected, setSelected] = useControlled<readonly string[]>(value, defaultValue, (next) => onChange?.([...next]));
  const chosen = selected.flatMap((id) => options.find((person) => person.id === id) ?? people.find((person) => person.id === id) ?? []);
  const names = listed(chosen.map((person) => person.name));
  const first = chosen[0];
  const avatarSize = size === "lg" ? "md" : size === "sm" ? "xs" : "sm";

  const face = chosen.length === 0
    ? <span className="du-workspace-unassigned"><Icon name="personAdd" size="sm" /></span>
    : chosen.length === 1 && first
      ? <PersonAvatar person={first} size={avatarSize} decorative />
      : <span aria-hidden="true" className="du-foundation-avatars">{chosen.slice(0, 3).map((person) => <PersonAvatar key={person.id} person={person} size={avatarSize} decorative />)}</span>;
  const text = chosen.length === 0
    ? <span className="du-workspace-placeholder">{placeholder}</span>
    : <span className="du-workspace-clip">{chosen.length > 2 ? w.andOthers(first?.name ?? "", chosen.length) : names}</span>;

  if (readOnly) {
    if (variant === "avatar") return chosen.length > 0 ? <AvatarStack people={chosen} max={3} size={avatarSize} label={label} /> : null;
    return <span className="du-workspace-assignee" data-variant="static" data-size={size}><span className="du-foundation-hidden">{label}：</span>{face}{text}</span>;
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
        className={cx("du-workspace-assignee", variant === "field" ? "du-foundation-field" : "du-workspace-root")}
        data-variant={variant}
        data-size={size}
        data-tone={invalid ? "danger" : undefined}
        aria-haspopup="dialog"
        aria-expanded={open}
        aria-label={`${label}：${names || placeholder}`}
        title={variant === "avatar" ? `${label}：${names || placeholder}` : undefined}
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
        {variant !== "avatar" && text}
        {variant === "field" && <Icon name="chevronDown" size="sm" className="du-workspace-assignee-arrow" />}
      </button>
      <Floating
        open={open}
        anchor={trigger}
        role="dialog"
        label={w.choose(label)}
        matchWidth={variant === "field"}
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
