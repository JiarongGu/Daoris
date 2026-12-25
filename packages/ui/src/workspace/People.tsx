import { useRef, useState } from "react";
import type { ReactNode } from "react";
import { Badge } from "../foundation/status.tsx";
import { Icon } from "../foundation/icon.tsx";
import type { Person, Presence } from "./types.ts";
import { cx, hueOf } from "./internal/util.ts";
import { Avatar as FaceAvatar, AvatarGroup } from "../foundation/avatar.tsx";
import { Floating } from "./internal/Floating.tsx";
import "./styles/base.css";
import "./styles/people.css";

const PRESENCE: Record<Presence, string> = { online: "在线", busy: "忙碌", away: "暂离", offline: "离线" };
const KIND = { human: "", agent: "智能体", team: "小组" } as const;

export function describePerson(person: Person): string {
  return [person.name, KIND[person.kind ?? "human"], person.role, person.presence && PRESENCE[person.presence]]
    .filter(Boolean)
    .join("，");
}

export interface AvatarProps {
  person: Person;
  size?: "xs" | "sm" | "md" | "lg" | "xl";
  /** 旁边已经写了名字时设为 true，读屏不重复念。 */
  decorative?: boolean;
  showPresence?: boolean;
  className?: string;
}

/** 一位协作者的头像。人是圆的，智能体与小组是方的，形状就分得清。 */
export function Avatar({ person, size = "md", decorative = false, showPresence = false, className }: AvatarProps) {
  const { kind = "human", name } = person;
  return (
    <FaceAvatar
      name={name}
      src={person.avatarUrl}
      size={size}
      shape={kind === "human" ? "circle" : "square"}
      hue={person.hue ?? hueOf(person.id)}
      presence={showPresence ? person.presence : undefined}
      decorative={decorative}
      className={cx(kind === "team" && "du-workspace-avatar-team", className)}
      {...(decorative ? {} : { "aria-label": describePerson(person), title: name })}
    />
  );
}

export interface PersonLineProps {
  person: Person;
  size?: "sm" | "md";
  /** 名字后的小标记，例如「你」。 */
  tag?: string;
  /** 代替职责的第二行，例如「正在看第三段」。 */
  note?: ReactNode;
  showPresence?: boolean;
}

/** 头像、名字、职责排成一行。 */
export function PersonLine({ person, size = "md", tag, note, showPresence = true }: PersonLineProps) {
  const second = note ?? person.role;
  return (
    <span className="du-workspace-root du-workspace-person" data-size={size}>
      <Avatar person={person} size={size} decorative showPresence={showPresence} />
      <span className="du-workspace-person-text">
        <span className="du-workspace-person-name">
          <span className="du-workspace-clip">{person.name}</span>
          {person.kind === "agent" && <Badge size="sm">智能体</Badge>}
          {person.kind === "team" && <Badge size="sm">小组</Badge>}
          {tag && <Badge size="sm" tone="accent">{tag}</Badge>}
        </span>
        {second && <span className="du-workspace-person-note">{second}</span>}
      </span>
      {showPresence && person.presence && <span className="du-foundation-hidden">{PRESENCE[person.presence]}</span>}
    </span>
  );
}

export interface PersonChipProps {
  person: Person;
  onRemove?: () => void;
  disabled?: boolean;
}

export function PersonChip({ person, onRemove, disabled }: PersonChipProps) {
  return (
    <span className="du-workspace-root du-workspace-chip">
      <Avatar person={person} size="xs" decorative />
      <span className="du-workspace-clip">{person.name}</span>
      {onRemove && (
        <button type="button" className="du-workspace-chip-remove" aria-label={`移除${person.name}`} disabled={disabled} onClick={onRemove}>
          <Icon name="close" size="xs" />
        </button>
      )}
    </span>
  );
}

export interface AvatarStackProps {
  people: readonly Person[];
  /** 最多露出几位，其余收进「+N」，点开看全部。 */
  max?: number;
  size?: AvatarProps["size"];
  label?: string;
}

export function AvatarStack({ people, max = 4, size = "sm", label = "参与者" }: AvatarStackProps) {
  const more = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  if (people.length === 0) return null;
  // 只多出一位时直接露出来，「+1」不比头像省地方
  const shown = people.length <= max + 1 ? people : people.slice(0, max);
  const hidden = people.length - shown.length;
  return (
    <span className="du-workspace-root">
      <AvatarGroup
        label={`${label}：${people.map((person) => person.name).join("、")}`}
        size={size}
        max={shown.length}
        more={() => (
          <button
            ref={more}
            type="button"
            className="du-foundation-avatar-more"
            aria-expanded={open}
            aria-label={`查看全部 ${people.length} 位${label}`}
            onClick={() => setOpen(!open)}
          >
            +{hidden}
          </button>
        )}
      >
        {people.map((person) => <Avatar key={person.id} person={person} size={size} />)}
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
