import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useWorkspaceWords } from "./words.ts";
import { useRef, useState } from "react";
import type { ReactNode } from "react";
import { Empty } from "../foundation/empty.tsx";
import { Icon } from "../foundation/icon.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import type { Awaitable, Person } from "./types.ts";
import type { AssigneeOption } from "./AssigneePicker.tsx";
import { PeoplePalette } from "./AssigneePicker.tsx";
import { PersonLine } from "./People.tsx";
import { useAction } from "./internal/hooks.ts";
import { Floating } from "./internal/Floating.tsx";
import "./styles/base.css";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import { SkeletonRows } from "../foundation/loading.tsx";
import { Callout } from "../foundation/feedback.tsx";
import "./styles/people.css";

export interface Duty {
  value: string;
  label: string;
  /** 这个分工能做什么。 */
  hint?: string;
}

export interface Participant extends Person {
  duty?: string;
  /** 此刻在做什么，例如「正在核对报价」。 */
  activity?: ReactNode;
  /** 不能移除的原因，例如「发起人」。 */
  fixed?: string;
}

export interface ParticipantsProps extends RootProps<HTMLElement> {
  people: readonly Participant[];
  duties?: readonly Duty[];
  currentUserId?: string;
  title?: string;
  /** 可以加入的人；已经在场的会自动排除。 */
  candidates?: readonly AssigneeOption[];
  onAdd?: (ids: string[]) => Awaitable<unknown>;
  onRemove?: (id: string) => Awaitable<unknown>;
  onDutyChange?: (id: string, duty: string) => Awaitable<unknown>;
  loading?: boolean;
  readOnly?: boolean;
}

/** 谁在场、各管什么。分工名称由使用方给，不预设角色。 */
export function Participants({
  people, duties = [], currentUserId, title: ownTitle, candidates, onAdd, onRemove, onDutyChange, loading = false, readOnly = false, className, style, ref,
}: ParticipantsProps) {
  const w = useWorkspaceWords();
  const title = ownTitle ?? w.participants;
  const add = useRef<HTMLButtonElement>(null);
  const [adding, setAdding] = useState(false);
  const [picked, setPicked] = useState<string[]>([]);
  const action = useAction();
  const open = candidates?.filter((person) => !people.some((present) => present.id === person.id)) ?? [];

  const closePicker = () => {
    setAdding(false);
    setPicked([]);
    add.current?.focus();
  };
  const confirm = () => {
    const ids = picked;
    closePicker();
    if (ids.length > 0 && onAdd) void action.run("add", () => onAdd(ids));
  };

  return (
    <section style={style} ref={ref} className={cx("du-workspace-root du-workspace-participants", className)} aria-label={title}>
      <header className="du-workspace-head">
        <h3>{title}</h3>
        {!loading && <span className="du-workspace-count">{people.length}</span>}
        {!readOnly && onAdd && candidates && (
          <Button size="sm" variant="ghost" icon="personAdd" ref={add} className="du-workspace-push" busy={action.pending === "add"} disabled={loading || open.length === 0} aria-expanded={adding} onClick={() => setAdding(!adding)} disabledReason={open.length === 0 ? w.noOneToAdd : undefined}>
            {w.join}
          </Button>
        )}
      </header>
      <Floating
        open={adding}
        anchor={add}
        align="end"
        role="dialog"
        label={w.chooseToAdd}
        className="du-workspace-palette-pop"
        onClose={(reason) => {
          if (reason === "escape") closePicker();
          else {
            setAdding(false);
            setPicked([]);
          }
        }}
      >
        <PeoplePalette options={open} selected={picked} onSelectedChange={setPicked} multiple onDone={confirm} label={w.canBeAdded} />
      </Floating>
      {action.error && <Callout size="sm" tone="danger" live onDismiss={action.clear}>{action.error}</Callout>}
      {loading ? <SkeletonRows rows={3} label={w.loadingPeople} /> : people.length === 0 ? (
        <Empty art={<Icon name="person" size="lg" />} title={w.noOneJoined} description={w.joinedHint} />
      ) : (
        <ul className="du-workspace-list">
          {people.map((person) => {
            const duty = duties.find((item) => item.value === person.duty);
            const busy = action.pending === person.id;
            return (
              <li key={person.id} className="du-workspace-participant" aria-busy={busy || undefined}>
                <PersonLine person={person} tag={person.id === currentUserId ? w.you : undefined} description={person.activity} />
                {!readOnly && onDutyChange && duties.length > 0 ? (
                  <MenuButton label={w.dutyOf(person.name, duty?.label ?? w.undecided)} variant="ghost" disabled={busy} entries={duties.map((item) => ({
                      id: item.value,
                      label: item.label,
                      description: item.hint,
                      checked: item.value === person.duty,
                      onSelect: () => {
                        if (item.value !== person.duty) void action.run(person.id, () => onDutyChange(person.id, item.value));
                      },
                    }))}>
                    {duty?.label ?? w.undecided}
                  </MenuButton>
                ) : duty && <span className="du-workspace-duty">{duty.label}</span>}
                {!readOnly && onRemove && (
                  <IconButton size="sm" icon="close" label={w.removePerson(person.name)} disabledReason={person.fixed ? w.cannotRemove(person.fixed) : undefined} disabled={busy} onClick={() => void action.run(person.id, () => onRemove(person.id))} />
                )}
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}
