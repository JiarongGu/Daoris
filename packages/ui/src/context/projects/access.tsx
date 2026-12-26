import { isComposing } from "../../foundation/utils.ts";
import { useRef, useState } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { useTask } from "../core/hooks.ts";
import { matches } from "../core/text.ts";
import type { Actor, Awaitable, RootProps } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorMark, Section } from "../parts/basics.tsx";
import { Floating } from "../parts/floating.tsx";
import type { ProjectRole } from "./types.ts";
import "../parts/parts.css";
import { ChoiceMenu } from "../../navigation/overlay/MenuButton.tsx";
import { RadioGroup } from "../../forms/choice/Choice.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import "./projects.css";

export interface ProjectMember { actor: Actor; role: ProjectRole }

export interface ProjectAccessProps extends RootProps {
  visibility: "private" | "team";
  onVisibilityChange?: (visibility: "private" | "team") => Awaitable;
  members: readonly ProjectMember[];
  /** 可以添加的人；已在项目里的会自动去掉。 */
  candidates?: readonly Actor[];
  onAdd?: (actor: Actor, role: ProjectRole) => Awaitable;
  onRoleChange?: (member: ProjectMember, role: ProjectRole) => Awaitable;
  onRemove?: (member: ProjectMember) => Awaitable;
  /** 当前的人，列表里会写“你”。 */
  selfId?: string;
}

/** 谁能用这个项目，各能做什么。最后一位拥有者不能降级或移除。 */
export function ProjectAccess({ visibility, onVisibilityChange, members, candidates = [], onAdd, onRoleChange, onRemove, selfId, className, id }: ProjectAccessProps) {
  const { project: w, common } = useContextWords();
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const anchor = useRef<HTMLButtonElement>(null);
  const task = useTask();
  const owners = members.filter((member) => member.role === "owner").length;
  const found = candidates.filter((actor) => !members.some((member) => member.actor.id === actor.id) && matches(query, actor.name, actor.role));
  return (
    <Section id={id} className={className} title={w.access} description={w.accessHint} actions={onAdd && <Button ref={anchor} size="sm" icon="plus" aria-haspopup="dialog" aria-expanded={open} onClick={() => setOpen(!open)}>{w.invite}</Button>}>
      {onVisibilityChange && <RadioGroup layout="cards" size="sm" aria-label={w.access} columns={2} value={visibility} onChange={(next) => void task.run(() => onVisibilityChange(next))} options={[{ value: "private", label: w.private, description: w.privateHint, icon: "lock" }, { value: "team", label: w.team, description: w.teamHint, icon: "people" }]} />}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <ul className="du-context-lines">
        {members.map((member) => {
          const last = member.role === "owner" && owners === 1;
          return (
            <li key={member.actor.id} className="du-context-thread">
              <ActorMark actor={member.actor} size="md" />
              <div className="du-context-grow">
                <div className="du-context-clip">{member.actor.name}{member.actor.id === selfId && <span className="du-context-faint">（{common.you}）</span>}</div>
                {member.actor.role && <div className="du-context-note du-context-clip">{member.actor.role}</div>}
              </div>
              {onRoleChange
                ? <ChoiceMenu label={member.actor.name} variant="ghost" align="end" value={member.role} onChange={(role) => void task.run(() => onRoleChange(member, role))} options={(["owner", "editor", "viewer"] as const).map((value) => ({ value, label: w.roles[value], description: w.roleHints[value], disabledReason: last && value !== "owner" ? w.lastOwner : undefined }))} />
                : <span className="du-context-note">{w.roles[member.role]}</span>}
              {onRemove && <IconButton size="sm" icon="close" label={`${w.removeMember}：${member.actor.name}`} disabledReason={last ? w.lastOwner : undefined} action={() => task.run(() => onRemove(member))} />}
            </li>
          );
        })}
      </ul>
      {open && onAdd && (
        <Floating anchor={anchor} align="end" label={w.invite} onClose={() => { setOpen(false); setQuery(""); }} className="du-context-picker">
          <SearchField autoFocus label={w.invitePlaceholder} value={query} onChange={setQuery} onKeyDown={(event) => { const only = found[0]; if (event.key !== "Enter" || isComposing(event)) return; event.preventDefault(); if (only && query) void task.run(() => onAdd(only, "viewer")); }} />
          <ul className="du-context-picker-list">
            {found.map((actor) => <li key={actor.id}><button type="button" className="du-context-picker-row" onClick={() => void task.run(() => onAdd(actor, "viewer"))}><ActorMark actor={actor} size="sm" /><span className="du-context-grow">{actor.name}</span>{actor.role && <small className="du-context-faint">{actor.role}</small>}</button></li>)}
            {found.length === 0 && <li className="du-context-note du-context-pad">{w.inviteEmpty}</li>}
          </ul>
        </Floating>
      )}
    </Section>
  );
}
