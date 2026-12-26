/*
  几位在同一段对话里，各用各的模型。一枚写着有几位，或者只画脸；打开是一列名字，每位后面是正在用的，选好还没换上的写在它后面。
  点一位就是去换他的。换的单子由应用打开，这里只说点了谁。
*/
import type { ReactNode } from "react";
import { ParticipantMark, ParticipantStack } from "../../conversation/parts/person.tsx";
import type { Participant } from "../../conversation/types.ts";
import { OptionList } from "../core/options.tsx";
import { PickerChip } from "../parts/chip.tsx";
import "../styles/pickers.css";

export interface RunSeat {
  who: Participant;
  /** 正在用的模型和强度，或者为什么现在说不出。 */
  now: string;
  /** 已经选定、还没换上的。 */
  next?: string | undefined;
  /** 用的和选的不一样，或者别的要留意的一句。 */
  caution?: string | undefined;
  /** 为什么不能换，例如他已经离开。 */
  unavailable?: string | undefined;
}

export interface RunRosterProps {
  /** 单子和按钮的名字。 */
  label: string;
  seats: readonly RunSeat[];
  /** 点的是哪一位，给的是 `who.id`。 */
  onSelect: (id: string) => void;
  /** 眼下说的是哪几位，按钮上画他们的脸。不写就是全部。 */
  selected?: readonly string[] | undefined;
  /** 按钮上的字。不写就只画脸。 */
  children?: ReactNode;
}

export function RunRoster({ label, seats, onSelect, selected, children }: RunRosterProps) {
  const shown = selected ? seats.filter(({ who }) => selected.includes(who.id)) : seats, waits = shown.some(({ next }) => next), people = shown.map(({ who }) => who);
  const chip = (
    <PickerChip data-part="people" title={label} hint={label} aria-label={label} width={340} align="end" tone={children && waits ? "accent" : "neutral"} arrow={!!children}
      icon={people.length === 1 ? <ParticipantMark who={people[0]!} size="xs" /> : <ParticipantStack people={people} most={3} size="xs" />}
      panel={close => <OptionList label={label} value={selected?.length === 1 ? selected[0] : undefined} onSelect={id => { close(); onSelect(id); }}
        items={seats.map(({ who, now, next, caution, unavailable }) => ({ id: who.id, label: who.name, icon: <ParticipantMark who={who} size="sm" />, tags: who.role ? [who.role] : undefined, unavailable, more: !unavailable,
          description: <>{now}{next && <span className="du-prompt-run-next"> → {next}</span>}{caution && <span className="du-prompt-run-caution"> · {caution}</span>}</> }))} />}>
      {children}
    </PickerChip>
  );
  // 只画脸的那一枚站在 RunSwitch 里，写了字的自己站一格。
  return children ? <span className="du-prompt-run-switch">{chip}</span> : chip;
}
