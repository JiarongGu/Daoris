/*
  和谁聊。一位、几位还是不指定，都从同一份名单里来：有自己样子的先看见脸，再是名字、负责什么、适用在哪里。
  名单在三个地方：发送旁边的一枚、文字上面的一行、输入框下面的几个位子。各位以什么角色来，另有一枚。
*/
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { TextButton } from "../../foundation/button.tsx";
import { firstFocusable } from "../../foundation/focus.ts";
import { Icon, type IconName } from "../../foundation/icon.tsx";
import { ParticipantMark, ParticipantStack } from "../../conversation/parts/person.tsx";
import { Layer } from "../core/layer.tsx";
import { filterOptions, OptionList, type OptionItem } from "../core/options.tsx";
import { PickerChip, PromptChip } from "../parts/chip.tsx";
import type { Participant } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/menu.css";
import "../styles/pickers.css";

export interface Recipient {
  who: Participant;
  /** 负责什么，一两句话。 */
  duty?: string | undefined;
  /** 适用在哪里，例如常在的项目。 */
  scope?: string | undefined;
  /** 行尾的短语：在忙什么、用什么模型。 */
  note?: string | undefined;
  /** 相邻的同组共用一个小标题。 */
  group?: string | undefined;
  /** 只能单独交给这一位，不和别人一起。 */
  alone?: boolean | undefined;
  /** 为什么现在不能收。 */
  unavailable?: string | undefined;
}

/** 列表下面的入口：去管理名单。 */
export interface RecipientMore { label: string; icon?: IconName; onSelect: () => void }

const many = 6;

function optionOf({ who, duty, scope, note, group, alone, unavailable }: Recipient, also?: string): OptionItem {
  return { id: who.id, label: who.name, icon: <ParticipantMark who={who} size="md" />, tags: who.role ? [who.role] : undefined, group, unavailable, end: unavailable ? undefined : note, also: alone ? undefined : also,
    description: duty || scope ? <>{duty && <span className="du-prompt-people-duty">{duty}</span>}{scope && <span className="du-prompt-people-scope">{scope}</span>}</> : undefined,
    keywords: [who.role, who.maker, who.model, note, duty, scope].filter((word): word is string => !!word) };
}
const without = (ids: readonly string[], id: string) => ids.filter(other => other !== id);

/** 去管理名单的那一行，连同怎么点的一句话。 */
function foot(hint: ReactNode, more: RecipientMore | undefined, close: () => void) {
  return hint || more ? <>{hint}{more && <TextButton tone="neutral" {...(more.icon ? { icon: more.icon } : {})} onClick={() => { close(); more.onSelect(); }} className="du-prompt-link du-prompt-people-more">{more.label}</TextButton>}</> : undefined;
}

export interface RecipientLineProps extends RootProps {
  people: readonly Recipient[];
  /** 空数组是发给所有人。 */
  value: readonly string[];
  onChange: (ids: string[]) => void;
  /** 不选人时的说法，默认“所有人”。 */
  everyone?: string;
}

/** 发给谁。没有指定就是所有人；指定了几位，每一位都看得见、去得掉。 */
export function RecipientLine({ people, value, onChange, everyone, className, style, ref }: RecipientLineProps) {
  const words = usePromptWords();
  const anchor = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const chosen = people.filter(person => value.includes(person.who.id));
  const toggle = (id: string) => onChange(value.includes(id) ? without(value, id) : [...value, id]);
  return (
    <div style={style} ref={ref} className={cx("du-prompt-to", className)} role="group" aria-label={words.to.title}>
      <span className="du-prompt-to-label">{words.to.title}</span>
      {chosen.map(({ who, note, unavailable }) => (
        <span key={who.id} className="du-prompt-person" data-off={unavailable ? "" : undefined} title={unavailable ?? note}>
          <ParticipantMark who={who} size="xs" /><span>{who.name}</span>
          <button type="button" aria-label={words.to.remove(who.name)} onClick={() => { onChange(without(value, who.id)); anchor.current?.focus(); }}><Icon name="close" size="xs" /></button>
        </span>
      ))}
      <button ref={anchor} type="button" className="du-prompt-to-add" aria-haspopup="dialog" aria-expanded={open} aria-label={chosen.length ? words.to.add : `${words.to.title}：${everyone ?? words.to.all}`} onClick={() => setOpen(!open)}>
        {chosen.length ? <Icon name="plus" size="sm" /> : <>{everyone ?? words.to.all}<Icon name="chevronDown" size="xs" /></>}
      </button>
      <Layer open={open} onClose={() => setOpen(false)} anchor={anchor} label={words.to.title} width={360}>
        <OptionList className="du-prompt-people" label={words.to.title} multiple value={value} onSelect={toggle} {...(people.length > many ? { search: words.to.search } : {})} items={people.map(person => optionOf(person))}
          footer={value.length ? <TextButton tone="neutral" onClick={() => { onChange([]); setOpen(false); }} className="du-prompt-link">{everyone ?? words.to.all}</TextButton> : undefined} />
      </Layer>
    </div>
  );
}

export interface RecipientPickerProps extends RootProps<HTMLButtonElement> {
  /** 页面已经陈列了所有候选时，回到同一处选择。 */
  browse?: () => void;
  people: readonly Recipient[];
  /** 选中的几位。空数组是不指定。 */
  value: readonly string[];
  onChange?: (ids: string[]) => void;
  /** 这一枚选的是什么，默认“发给”。 */
  label?: string;
  /** 不指定时的说法，默认“所有人”，和它会怎么做。 */
  everyone?: string;
  everyoneDetail?: string;
  everyoneIcon?: IconName;
  more?: RecipientMore | undefined;
  /** 列表先往哪边开，和按钮的哪一头对齐。 */
  side?: "top" | "bottom";
  align?: "start" | "end";
  open?: boolean;
  onOpenChange?: (open: boolean) => void;
  disabled?: boolean;
}

/** 交给谁。点名字是只和这一位，列表随即收起；行尾的加号再添一位，列表不关。已经有几位时，点名字也是添上或去掉。收不了的写明原因。 */
export function RecipientPicker({ browse, people, value, onChange, label, everyone, everyoneDetail, everyoneIcon = "people", more, side, align = "end", open, onOpenChange, disabled, className, style, ref }: RecipientPickerProps) {
  const words = usePromptWords(), title = label ?? words.to.title, all = everyone ?? words.to.all;
  const chosen = value.flatMap(id => people.find(({ who }) => who.id === id) ?? []), [one] = chosen, several = chosen.length > 1, off = chosen.find(({ unavailable }) => unavailable);
  const joins = people.filter(({ alone }) => !alone).length > 1, names = words.list(chosen.map(({ who }) => who.name));
  const said = `${title}：${[one ? names : all, !several && one?.note, off?.unavailable].filter(Boolean).join(" · ")}`;
  const mark = several ? <ParticipantStack people={chosen.map(({ who }) => who)} most={3} size="xs" /> : one ? <ParticipantMark who={one.who} size="xs" /> : everyoneIcon;
  const name = chosen.length > 2 ? words.to.people(chosen.length) : one ? names : all;
  if (browse) return <PromptChip style={style} ref={ref} className={cx("du-prompt-to-one", className)} aria-haspopup="dialog" onClick={browse} hint={said} aria-label={said} tone={off ? "warning" : "neutral"}
    icon={mark} end={several ? undefined : one?.who.model}>{name}</PromptChip>;
  const toggle = (id: string) => onChange?.(value.includes(id) ? without(value, id) : [...chosen.flatMap(({ who, alone }) => alone ? [] : who.id), id]);
  const items: OptionItem[] = [{ id: "", label: all, icon: everyoneIcon, description: everyoneDetail }, ...people.map(person => optionOf(person, joins ? (value.includes(person.who.id) ? words.to.leave : words.to.also)(person.who.name) : undefined))];
  return (
    <PickerChip style={style} ref={ref} className={cx("du-prompt-to-one", className)} title={title} width={380} align={align} {...(side ? { side } : {})} {...(open === undefined ? {} : { open })} {...(onOpenChange ? { onOpenChange } : {})} disabled={disabled} hint={said} aria-label={said}
      tone={off ? "warning" : "neutral"} icon={mark} end={several ? undefined : one?.who.model}
      panel={close => <OptionList className="du-prompt-people" label={title} value={value.length ? value : [""]} items={items} {...(people.length > many ? { search: words.to.search } : {})} {...(joins ? { onAlso: toggle } : {})}
        onSelect={id => {
          if (several && items.find(item => item.id === id)?.also) return toggle(id);
          onChange?.(id ? [id] : []);
          close();
        }}
        footer={foot(several ? <TextButton tone="neutral" className="du-prompt-link" onClick={() => { onChange?.([]); close(); }}>{words.to.clear}</TextButton> : joins && <span>{words.to.how}</span>, more, close)} />}>
      {name}
    </PickerChip>
  );
}

export interface RecipientPartsProps extends RootProps<HTMLButtonElement> {
  browse?: () => void;
  /** 每一位，和现在的角色。 */
  people: readonly { who: Participant; part: string }[];
  /** 可以选的角色，名字就是角色名。 */
  parts: readonly Recipient[];
  onChange?: (id: string, part: string) => void;
  more?: RecipientMore | undefined;
  side?: "top" | "bottom";
}

/** 各位以什么角色来。一位时直接是角色的列表；几位时先选是谁的。没有列出来的角色可以照着写。 */
export function RecipientParts({ browse, people, parts, onChange, more, side, className, style, ref }: RecipientPartsProps) {
  const words = usePromptWords(), [one] = people, several = people.length > 1;
  if (!one) return null;
  const held = people.map(({ part }) => parts.find(({ who }) => who.name === part)), missing = people.some(({ part }) => !part), off = held.find(part => part?.unavailable)?.unavailable;
  const names = words.list([...new Set(people.flatMap(({ part }) => part || []))]), title = several ? words.to.parts : words.to.partOf(one.who.name);
  const said = `${title}：${[...several ? people.map(({ who, part }) => `${who.name} ${part || words.to.noPart}`) : [one.part || words.to.noPart, held[0]?.note], off].filter(Boolean).join(" · ")}`;
  const name = missing ? words.to.noPart : several && new Set(people.map(({ part }) => part)).size > 2 ? words.to.parts : names;
  if (browse) return <PromptChip style={style} ref={ref} className={cx("du-prompt-to-part", className)} aria-haspopup="dialog" onClick={browse} hint={said} aria-label={said} tone={missing || off ? "warning" : "neutral"}
    end={several ? undefined : held[0]?.who.model}>{name}</PromptChip>;
  return (
    <PickerChip style={style} ref={ref} className={cx("du-prompt-to-part", className)} title={title} width={360} align="end" {...(side ? { side } : {})} hint={said} aria-label={said} tone={missing || off ? "warning" : "neutral"} end={several ? undefined : held[0]?.who.model}
      panel={close => <Parts people={people} parts={parts} onChange={onChange} more={more} close={close} />}>
      {name}
    </PickerChip>
  );
}

const writing = "\u0000write";

function Parts({ people, parts, onChange, more, close }: RecipientPartsProps & { close: () => void }) {
  const words = usePromptWords(), room = useRef<HTMLDivElement>(null), came = useRef(false), [at, go] = useState<string>(), [query, setQuery] = useState("");
  const one = people.length > 1 ? people.find(({ who }) => who.id === at) : people[0], name = query.trim();
  const known = useMemo(() => one?.part && !parts.some(({ who }) => who.name === one.part) ? [...parts, { who: { id: one.part, name: one.part } }] : parts, [parts, one?.part]);
  // 打开时焦点归弹出的那一层管，里面换了一页才由这里接着放。
  useEffect(() => {
    if (came.current && room.current) firstFocusable(room.current)?.focus();
    came.current = true;
  }, [at]);
  const turn = (id?: string) => { setQuery(""); go(id); };
  if (!one) return <div ref={room} className="du-prompt-panel"><OptionList className="du-prompt-people" label={words.to.parts} onSelect={turn}
    items={people.map(({ who, part }) => ({ id: who.id, label: who.name, icon: <ParticipantMark who={who} size="md" />, description: part || words.to.noPart, more: true, tone: part ? undefined : "warning" }))} /></div>;
  const items = filterOptions(known.map(part => ({ ...optionOf(part), id: part.who.name })), query);
  if (name && !known.some(({ who }) => who.name === name)) items.push({ id: writing, label: name, icon: "plus" });
  return <div ref={room} className="du-prompt-panel">
    {people.length > 1 && <button type="button" className="du-prompt-menu-back du-prompt-panel-back" onClick={() => turn()}><Icon name="chevronLeft" size="md" /><ParticipantMark who={one.who} size="xs" /><span>{one.who.name}</span></button>}
    <OptionList className="du-prompt-people" label={words.to.partOf(one.who.name)} items={items} filter={false} value={one.part} search={words.to.searchPart} query={query} onQueryChange={setQuery} empty={words.to.noParts}
      onSelect={id => { onChange?.(one.who.id, id === writing ? name : id); if (people.length > 1) turn(); else close(); }} footer={foot(undefined, more, close)} />
  </div>;
}

export interface RecipientSeatsProps extends RootProps {
  grid?: boolean;
  activePart?: string | undefined;
  people: readonly Recipient[];
  value: readonly string[];
  onChange: (ids: string[]) => void;
  /** 这一排是什么，例如“和谁聊”。 */
  label: string;
  /** 最后一格：看全部，或者再添一位。 */
  more?: { label: string; description?: string; icon?: IconName; onSelect: () => void } | undefined;
}

/** 输入框下面的几个位子。点一位就和这一位聊，再点一次放开；已经有人时，别的位子上多一枚加号，是一起聊。 */
export function RecipientSeats({ grid, activePart, people, value, onChange, label, more, className, style, ref }: RecipientSeatsProps) {
  const words = usePromptWords();
  return (
    <div style={style} ref={ref} className={cx("du-prompt-seats", className)} data-grid={grid || undefined} role="group" aria-label={label}>
      {people.map(({ who, duty, scope, unavailable, alone: single, note, group }) => {
        const on = value.includes(who.id) || !!single && who.name === activePart, alone = on && (single || value.length === 1), about = duty ?? scope;
        return <div key={who.id} className="du-prompt-seat" data-on={on || undefined} data-kind={grid ? single ? "role" : "person" : undefined}>
          <button type="button" className="du-prompt-seat-open" aria-pressed={on} disabled={!!unavailable && !on && !(grid && single)} title={[who.name, who.role, duty, scope, note, unavailable].filter(Boolean).join("\n")} onClick={() => onChange(alone && !(grid && single) ? [] : [who.id])}>
            <ParticipantMark who={who} size={grid ? "lg" : "md"} />
            <span className="du-prompt-seat-words"><span className="du-prompt-seat-name"><b>{who.name}</b>{!grid && who.role && <small>{who.role}</small>}</span>
              {grid && <span className="du-prompt-seat-caption">{note || who.role || group}</span>}
              {!grid && (unavailable ?? about) && <span className="du-prompt-seat-duty">{unavailable ?? about}</span>}</span>
            {grid && (unavailable ?? about) && <span className="du-prompt-seat-duty">{unavailable ?? about}</span>}
          </button>
          {!single && value.length > 0 && !alone && (!unavailable || on) && <button type="button" className="du-prompt-seat-also" aria-label={(on ? words.to.leave : words.to.also)(who.name)} title={(on ? words.to.leave : words.to.also)(who.name)}
            onClick={() => onChange(on ? without(value, who.id) : [...value, who.id])}><Icon name={on ? "check" : "plus"} size="md" /></button>}
          {alone && <span className="du-prompt-seat-also" aria-hidden="true"><Icon name="check" size="md" /></span>}
        </div>;
      })}
      {more && <div className="du-prompt-seat" data-more><button type="button" className="du-prompt-seat-open" onClick={more.onSelect}>
        <span className="du-prompt-seat-none" aria-hidden="true"><Icon name={more.icon ?? "more"} size="md" /></span>
        <span className="du-prompt-seat-words"><span className="du-prompt-seat-name"><b>{more.label}</b></span>{more.description && <span className="du-prompt-seat-duty">{more.description}</span>}</span>
      </button></div>}
    </div>
  );
}
