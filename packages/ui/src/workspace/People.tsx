import type { RootProps } from "../foundation/utils.ts";
import { useWords } from "../foundation/words.tsx";
import { useWorkspaceWords, type WorkspaceWords } from "./words.ts";
import { Person as NameLine } from "../foundation/person.tsx";
import { useRef, useState } from "react";
import type { ReactNode } from "react";
import { Badge, Tag } from "../foundation/status.tsx";
import type { Person } from "./types.ts";
import { cx } from "./internal/util.ts";
import { Avatar as FaceAvatar, AvatarGroup } from "../foundation/avatar.tsx";
import { Floating } from "./internal/Floating.tsx";
import "./styles/base.css";
import "./styles/people.css";


export function describePerson(person: Person, w: WorkspaceWords): string {
  return [person.name, person.kind && person.kind !== "human" && w.kinds[person.kind], person.role, person.presence && w.presence[person.presence]]
    .filter(Boolean)
    .join("，");
}

export interface PersonAvatarProps extends RootProps<HTMLSpanElement> {
  person: Person;
  size?: "xs" | "sm" | "md" | "lg" | "xl";
  /** 旁边已经写了名字时设为 true，读屏不重复念。 */
  decorative?: boolean;
  showPresence?: boolean;
}

/** 一位协作者的头像。人是圆的，智能体与小组是方的，形状就分得清。 */
export function PersonAvatar({ person, size = "md", decorative = false, showPresence = false, className, style, ref }: PersonAvatarProps) {
  const w = useWorkspaceWords();
  const { kind = "human", name } = person;
  return (
    <FaceAvatar ref={ref} style={style}
      name={name}
      src={person.avatarUrl}
      size={size}
      kind={kind === "human" ? "person" : kind}
      hue={person.hue}
      presence={showPresence ? person.presence : undefined}
      decorative={decorative}
      className={cx(kind === "team" && "du-workspace-avatar-team", className)}
      {...(decorative ? {} : { "aria-label": describePerson(person, w), title: name })}
    />
  );
}

export interface PersonLineProps extends RootProps<HTMLSpanElement> {
  person: Person;
  size?: "sm" | "md";
  /** 名字后的小标记，例如「你」。 */
  tag?: string;
  /** 代替职责的第二行，例如「正在看第三段」。 */
  description?: ReactNode;
  showPresence?: boolean;
}

/** 头像、名字、职责排成一行。 */
export function PersonLine({ person, size = "md", tag, description, showPresence = true, className, style, ref }: PersonLineProps) {
  const w = useWorkspaceWords();
  return (
    <NameLine ref={ref} style={style} className={cx("du-workspace-root du-workspace-person", className)} name={person.name} avatar={<PersonAvatar person={person} size={size} decorative showPresence={showPresence} />}
      details={[person.kind && person.kind !== "human" && w.kinds[person.kind]]}
      tags={<>
        {tag && <Badge size="sm" tone="accent">{tag}</Badge>}
        {showPresence && person.presence && <span className="du-foundation-hidden">{w.presence[person.presence]}</span>}
      </>}
      description={description ?? person.role} />
  );
}

export interface PersonChipProps extends RootProps<HTMLSpanElement> {
  person: Person;
  onRemove?: () => void;
  disabled?: boolean;
}

export function PersonChip({ person, onRemove, disabled, className, style, ref }: PersonChipProps) {
  const w = useWorkspaceWords();
  return (
    <Tag ref={ref} className={className} style={style} icon={<PersonAvatar person={person} size="xs" decorative />} onRemove={onRemove} removeLabel={w.removePerson(person.name)} disabled={disabled}>{person.name}</Tag>
  );
}

export interface AvatarStackProps extends RootProps<HTMLSpanElement> {
  people: readonly Person[];
  /** 最多露出几位，其余收进「+N」，点开看全部。 */
  max?: number;
  size?: PersonAvatarProps["size"];
  label?: string;
}

export function AvatarStack({ people, max = 4, size = "sm", label: ownLabel, className, style, ref }: AvatarStackProps) {
  const { list: listed } = useWords();
  const w = useWorkspaceWords();
  const label = ownLabel ?? w.participants;
  const more = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  if (people.length === 0) return null;
  // 只多出一位时直接露出来，「+1」不比头像省地方
  const shown = people.length <= max + 1 ? people : people.slice(0, max);
  const hidden = people.length - shown.length;
  return (
    <span style={style} ref={ref} className={cx("du-workspace-root", className)}>
      <AvatarGroup
        label={`${label}：${listed(people.map((person) => person.name))}`}
        size={size}
        max={shown.length}
        more={() => (
          <button
            ref={more}
            type="button"
            className="du-foundation-avatar-more"
            aria-expanded={open}
            aria-label={w.showAll(people.length, label)}
            onClick={() => setOpen(!open)}
          >
            +{hidden}
          </button>
        )}
      >
        {people.map((person) => <PersonAvatar key={person.id} person={person} size={size} />)}
      </AvatarGroup>
      <Floating
        open={open}
        anchor={more}
        label={label}
        role="group"
        className="du-workspace-people-pop"
        onClose={(reason) => {
          setOpen(false);
          if (reason === "escape") more.current?.focus();
        }}
      >
        <ul className="du-workspace-list">
          {people.map((person) => <li key={person.id}><PersonLine person={person} size="sm" /></li>)}
        </ul>
      </Floating>
    </span>
  );
}
