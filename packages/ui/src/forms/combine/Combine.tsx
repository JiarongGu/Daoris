import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useRef, useState } from "react";
import type { ClipboardEvent, ReactNode } from "react";
import { Button, IconButton, TextButton } from "../../foundation/Button.tsx";
import { cx, moveItem, newId, useControlled } from "../core/base.ts";
import type { ChangeMeta, ValueChange } from "../core/base.ts";
import { Grip } from "../../foundation/Grip.tsx";
import { useReorder } from "../../foundation/reorder.ts";
import { useWords } from "../core/words.tsx";
import type { Words } from "../core/words.tsx";
import { FieldInside, useControl } from "../field/Field.tsx";
import type { ControlProps } from "../field/Field.tsx";
import { NumberField } from "../inputs/Number.tsx";
import { TextField } from "../inputs/Text.tsx";
import { MultiSelect, Select } from "../select/Select.tsx";
import type { Option } from "../select/options.ts";
import { Segmented } from "../choice/Choice.tsx";
import "../styles/base.css";
import "../styles/combine.css";

export interface InputGroupProps extends ControlProps, RootProps {
  children: ReactNode;
}

/** 把几个控件并成一个：协议 + 域名、数量 + 单位、输入 + 按钮。边线只画一圈，焦点落在哪一格就亮哪一格。 */
export function InputGroup({ className, children, style, ref, ...rest }: InputGroupProps) {
  const control = useControl(rest);
  return (
    <div style={style} ref={ref} {...control.region} role="group" data-size={control.size} data-tone={control.tone} className={cx("du-forms-joined", className)}>
      <FieldInside>{children}</FieldInside>
    </div>
  );
}

/** 刚移除的一项留一会儿，可以放回来 */
function useUndo<T>(restore: (item: T, at: number) => void) {
  const [gone, setGone] = useState<{ item: T; at: number; name: string } | null>(null);
  useEffect(() => {
    if (!gone) return;
    const timer = setTimeout(() => setGone(null), 8000);
    return () => clearTimeout(timer);
  }, [gone]);
  return {
    gone,
    keep: (item: T, at: number, name: string) => setGone({ item, at, name }),
    back: () => {
      if (gone) restore(gone.item, gone.at);
      setGone(null);
    },
  };
}

export interface ListEditorProps<T> extends ControlProps, RootProps {
  value: readonly T[];
  onChange: ValueChange<T[]>;
  /** 新的一项长什么样 */
  create: () => T;
  /** 画一项；change 交回改过的整项 */
  renderItem: (item: T, change: (next: T) => void, state: { index: number; disabled: boolean }) => ReactNode;
  nameOf?: (item: T, at: number) => string;
  /** 不给就由它自己记 */
  keyOf?: (item: T, at: number) => string;
  min?: number;
  max?: number;
  sortable?: boolean;
  addLabel?: string;
  empty?: ReactNode;
}

/** 可增减、可排序的一串。移除之后能撤销，新加的一项自动得到焦点。 */
export function ListEditor<T>(props: ListEditorProps<T>) {
  const {
    value, onChange: onValueChange, create, renderItem, nameOf = (_, at) => String(at + 1), keyOf, min = 0, max = Infinity, sortable = true, addLabel, empty,
    className, ...rest
  } = props;
  const words = useWords();
  const control = useControl(rest);
  const still = control.disabled || control.readOnly;
  const ids = useRef<string[]>([]);
  while (ids.current.length < value.length) ids.current.push(newId("r"));
  const box = useRef<HTMLUListElement>(null);
  const fresh = useRef<number | null>(null);
  useEffect(() => {
    if (fresh.current === null) return;
    box.current?.children[fresh.current]?.querySelector<HTMLElement>(".du-forms-row-body :is(input,textarea,button,[tabindex='0'])")?.focus();
    fresh.current = null;
  });
  const put = (next: T[], keys: string[], reason: ChangeMeta["reason"]) => {
    ids.current = keys;
    onValueChange(next, { reason });
  };
  const undo = useUndo<T>((item, at) => put([...value.slice(0, at), item, ...value.slice(at)], [...ids.current.slice(0, at), newId("r"), ...ids.current.slice(at)], "create"));
  const order = useReorder<HTMLUListElement>({
    keys: value.map((item, at) => keyOf?.(item, at) ?? ids.current[at]!),
    disabled: still,
    name: (at) => nameOf(value[at]!, at),
    onMove: (from, to) => put(moveItem(value, from, to), moveItem(ids.current, from, to), "move"),
  });
  return (
    <div style={props.style} ref={props.ref} {...control.region} role="group" data-tone={control.tone} className={cx("du-forms-rows", className)}>
      <FieldInside>
        {value.length ? (
          <ul
            data-reorder-box=""
            ref={(node) => {
              box.current = node;
              order.box.ref.current = node;
            }}
          >
            {value.map((item, at) => (
              <li key={keyOf?.(item, at) ?? ids.current[at]} className="du-forms-row" {...order.item(at)}>
                {sortable && !still ? <Grip {...order.handle(at)} className="du-forms-grip" /> : null}
                <div className="du-forms-row-body">
                  {renderItem(item, (next) => put(value.map((one, index) => (index === at ? next : one)), ids.current, "type"), { index: at, disabled: still })}
                </div>
                {still ? null : (
                  <IconButton size="md" icon="trash" label={words.removeItem(nameOf(item, at))} disabled={value.length <= min} onClick={() => {
                      undo.keep(item, at, nameOf(item, at));
                      put(value.filter((_, index) => index !== at), ids.current.filter((_, index) => index !== at), "remove");
                      // 焦点不能跟着那一行一起消失
                      requestAnimationFrame(() => {
                        const rows = box.current?.children;
                        const beside = rows?.[Math.min(at, (rows?.length ?? 1) - 1)];
                        (beside?.querySelector<HTMLElement>(":scope > .du-foundation-button") ?? document.getElementById(`${control.id}-add`))?.focus();
                      });
                    }} />
                )}
              </li>
            ))}
          </ul>
        ) : <div className="du-forms-rows-empty">{empty ?? words.noRows}</div>}
      </FieldInside>
      <div className="du-forms-rows-foot">
        {still ? null : (
          <Button variant="ghost" icon="plus" id={`${control.id}-add`} disabled={value.length >= max} onClick={() => {
              fresh.current = value.length;
              put([...value, create()], [...ids.current, newId("r")], "create");
            }}>{addLabel ?? words.addRow}
          </Button>
        )}
        <span role="status">
          {undo.gone ? <>{words.removed(undo.gone.name)}<TextButton onClick={undo.back}>{words.undo}</TextButton></> : null}
        </span>
      </div>
    </div>
  );
}

export interface KeyValue {
  key: string;
  value: string;
  /** 值平时盖住 */
  secret?: boolean;
}

/** 认得 .env 的写法：NAME=值、export NAME="值"、# 注释；也认 NAME: 值 */
export function readKeyValues(text: string): KeyValue[] {
  return text.split(/\r?\n/).flatMap((line) => {
    const found = /^\s*(?:export\s+)?([\w.-]+)\s*(?:=|:\s)\s*(.*?)\s*$/.exec(line);
    if (!found || /^\s*#/.test(line)) return [];
    const raw = found[2]!;
    const quoted = /^(["'`])([\s\S]*)\1$/.exec(raw);
    const key = found[1]!;
    return [{ key, value: quoted ? quoted[2]! : raw.replace(/\s+#.*$/, ""), secret: /secret|token|password|passwd|pwd|(?:api|access|private).?key/i.test(key) || undefined }];
  });
}

export interface KeyValueEditorProps extends ControlProps, RootProps {
  value?: readonly KeyValue[];
  defaultValue?: readonly KeyValue[];
  onChange?: ValueChange<KeyValue[]>;
  keyPlaceholder?: string;
  valuePlaceholder?: string;
  /** 名称的检查，返回说明就标红 */
  checkKey?: (key: string) => string | null | undefined;
  /** 每一行可以盖住值 */
  secrets?: boolean;
}

/** 名称与值，一行一对：环境变量、请求头、标签。粘贴多行自动拆开，同名的更新而不是重复。 */
export function KeyValueEditor(props: KeyValueEditorProps) {
  const { value, defaultValue, onChange: onValueChange, keyPlaceholder, valuePlaceholder, checkKey, secrets = true, className, ...rest } = props;
  const words = useWords();
  const [now, set] = useControlled<readonly KeyValue[], [ChangeMeta]>(
    value, defaultValue ?? [], onValueChange as ((next: readonly KeyValue[], meta: ChangeMeta) => void) | undefined,
  );
  const [open, setOpen] = useState<ReadonlySet<string>>(new Set());
  const counts = new Map<string, number>();
  for (const row of now) if (row.key) counts.set(row.key, (counts.get(row.key) ?? 0) + 1);
  const takeIn = (rows: KeyValue[], at: number) => {
    const next = [...now];
    const spare = next[at] && !next[at].key && !next[at].value ? next.splice(at, 1).length > 0 : false;
    let spot = spare ? at : at + 1;
    for (const row of rows) {
      const same = next.findIndex((one) => one.key === row.key);
      if (same >= 0) next[same] = { ...next[same]!, value: row.value };
      else {
        next.splice(spot, 0, row);
        spot += 1;
      }
    }
    set(next, { reason: "paste" });
  };
  return (
    <ListEditor<KeyValue> style={props.style} ref={props.ref}
      {...rest}
      className={cx("du-forms-pairs", className)}
      value={now}
      sortable={false}
      onChange={(next, meta) => set(next, meta)}
      create={() => ({ key: "", value: "" })}
      nameOf={(row, at) => row.key || String(at + 1)}
      empty={words.pasteRows}
      renderItem={(row, change, { index, disabled }) => {
        const problem = row.key && counts.get(row.key)! > 1 ? words.duplicateName : row.key ? checkKey?.(row.key) || null : row.value ? words.required : null;
        const hidden = Boolean(row.secret) && !open.has(row.key);
        const onPaste = (event: ClipboardEvent) => {
          const text = event.clipboardData.getData("text/plain");
          const rows = readKeyValues(text);
          if (!rows.length || (!text.includes("\n") && (row.key || !text.includes("=")))) return;
          event.preventDefault();
          takeIn(rows, index);
        };
        return (
          <>
            <TextField
              aria-label={`${words.name} ${index + 1}`}
              className="is-code"
              placeholder={keyPlaceholder ?? words.name}
              spellCheck={false}
              value={row.key}
              invalid={problem !== null}
              title={problem ?? undefined}
              onPaste={onPaste}
              onChange={(key) => change({ ...row, key })}
            />
            <TextField
              aria-label={`${words.value} ${row.key || index + 1}`}
              className="is-code"
              placeholder={valuePlaceholder ?? words.value}
              spellCheck={false}
              autoComplete="off"
              type={hidden ? "password" : "text"}
              value={row.value}
              onPaste={onPaste}
              onChange={(next) => change({ ...row, value: next })}
              end={secrets && !disabled ? (
                <IconButton size="xs" icon={hidden ? "eye" : "eyeOff"} label={hidden ? words.reveal : words.secret} onClick={() => {
                    const next = new Set(open);
                    if (hidden) next.add(row.key);
                    else next.delete(row.key);
                    setOpen(next);
                    if (!row.secret) change({ ...row, secret: true });
                  }} />
              ) : undefined}
            />
            {problem ? <p className="du-forms-note" data-tone="danger" role="alert">{problem}</p> : null}
          </>
        );
      }}
    />
  );
}

export type ConditionValue = string | number | null | readonly string[];

export interface Condition {
  id: string;
  field: string;
  operator: string;
  value: ConditionValue;
}

export interface ConditionGroup {
  id: string;
  /** all 全部满足，any 任一满足 */
  match: "all" | "any";
  items: readonly (Condition | ConditionGroup)[];
}

export interface ConditionField {
  value: string;
  label: string;
  icon?: ReactNode;
  type: "text" | "number" | "choice" | "choices" | "yes";
  options?: readonly Option<string>[];
  /** 不给就用这种类型的默认关系 */
  operators?: readonly { value: string; label: string; bare?: boolean }[];
}

type Relation = keyof Words["relations"];
const relations: Record<ConditionField["type"], readonly { value: Relation; bare?: boolean }[]> = {
  text: [
    { value: "contains" }, { value: "lacks" }, { value: "is" }, { value: "not" }, { value: "starts" }, { value: "empty", bare: true }, { value: "filled", bare: true },
  ],
  number: [{ value: "eq" }, { value: "ne" }, { value: "gt" }, { value: "lt" }, { value: "gte" }, { value: "lte" }],
  choice: [{ value: "is" }, { value: "not" }],
  choices: [{ value: "any" }, { value: "none" }],
  yes: [{ value: "yes", bare: true }, { value: "no", bare: true }],
};

/** 这个字段能用哪些关系，连同写给人看的名字 */
function operatorsOf(field: ConditionField, words: Words): readonly { value: string; label: string; bare?: boolean }[] {
  return field.operators ?? relations[field.type].map((one) => ({ ...one, label: words.relations[one.value] }));
}

const isGroup = (item: Condition | ConditionGroup): item is ConditionGroup => "match" in item;

export function emptyConditions(): ConditionGroup {
  return { id: newId("c"), match: "all", items: [] };
}

export interface ConditionEditorProps extends ControlProps, RootProps {
  fields: readonly ConditionField[];
  value: ConditionGroup;
  onChange: ValueChange<ConditionGroup>;
  /** 最多套几层 */
  depth?: number;
}

/** 筛选条件：字段、关系、值，可以成组。换字段时关系和值跟着换成合适的。 */
export function ConditionEditor({ fields, value, onChange: onValueChange, depth = 2, className, style, ref, ...rest }: ConditionEditorProps) {
  const control = useControl(rest);
  return (
    <div style={style} ref={ref} {...control.region} role="group" data-tone={control.tone} className={cx("du-forms-conditions", className)}>
      <FieldInside>
        <Group fields={fields} group={value} still={control.disabled || control.readOnly} level={1} depth={depth} onChange={(next, reason) => onValueChange(next, { reason })} />
      </FieldInside>
    </div>
  );
}

function fresh(field: ConditionField): Condition {
  const operators = field.operators ?? relations[field.type];
  return { id: newId("c"), field: field.value, operator: operators[0]!.value, value: field.type === "choices" ? [] : field.type === "number" || field.type === "choice" ? null : "" };
}

function Group({ fields, group, still, level, depth, onChange, onRemove }: {
  fields: readonly ConditionField[];
  group: ConditionGroup;
  still: boolean;
  level: number;
  depth: number;
  onChange: (next: ConditionGroup, reason: ChangeMeta["reason"]) => void;
  onRemove?: () => void;
}) {
  const words = useWords();
  const put = (at: number, item: Condition | ConditionGroup | null, reason: ChangeMeta["reason"]) =>
    onChange({ ...group, items: item ? group.items.map((one, index) => (index === at ? item : one)) : group.items.filter((_, index) => index !== at) }, reason);
  return (
    <div className="du-forms-condition-group" data-level={level} role="group" aria-label={group.match === "all" ? words.all : words.any}>
      <header>
        <Segmented
          aria-label={words.operator}
          size="sm"
          readOnly={still}
          value={group.match}
          options={[{ value: "all", label: words.all }, { value: "any", label: words.any }]}
          onChange={(match) => onChange({ ...group, match }, "pick")}
        />
        {onRemove && !still ? <IconButton size="xs" icon="close" label={words.removeGroup} onClick={onRemove} /> : null}
      </header>
      {group.items.length ? (
        <ul>
          {group.items.map((item, at) => (
            <li key={item.id}>
              {isGroup(item) ? (
                <Group fields={fields} group={item} still={still} level={level + 1} depth={depth} onChange={(next, reason) => put(at, next, reason)} onRemove={() => put(at, null, "remove")} />
              ) : <Line fields={fields} item={item} at={at} still={still} onChange={(next, reason) => put(at, next, reason)} />}
            </li>
          ))}
        </ul>
      ) : <p className="du-forms-about">{words.noConditions}</p>}
      {still ? null : (
        <footer>
          <Button size="sm" variant="ghost" icon="plus" onClick={() => fields[0] && onChange({ ...group, items: [...group.items, fresh(fields[0])] }, "create")}>{words.addCondition}
          </Button>
          {level < depth ? (
            <Button size="sm" variant="ghost" icon="plus" onClick={() => fields[0] && onChange({ ...group, items: [...group.items, { id: newId("c"), match: group.match === "all" ? "any" : "all", items: [fresh(fields[0])] }] }, "create")}>{words.addGroup}
            </Button>
          ) : null}
        </footer>
      )}
    </div>
  );
}

function Line({ fields, item, at, still, onChange }: {
  fields: readonly ConditionField[];
  item: Condition;
  at: number;
  still: boolean;
  onChange: (next: Condition | null, reason: ChangeMeta["reason"]) => void;
}) {
  const words = useWords();
  const field = fields.find((one) => one.value === item.field) ?? fields[0]!;
  const operators = operatorsOf(field, words);
  const operator = operators.find((one) => one.value === item.operator) ?? operators[0]!;
  const name = `${words.condition} ${at + 1}`;
  return (
    <div className="du-forms-condition">
      <Select
        size="sm"
        aria-label={`${name}：${words.field}`}
        readOnly={still}
        value={field.value}
        options={fields.map(({ value, label, icon }) => ({ value, label, icon }))}
        onChange={(next) => {
          const target = fields.find((one) => one.value === next);
          if (!target || target.value === item.field) return;
          const made = fresh(target);
          // 类型相同就留着已经填好的
          onChange(target.type === field.type && !target.options ? { ...item, field: target.value } : { ...made, id: item.id }, "pick");
        }}
      />
      <Select size="sm" aria-label={`${name}：${words.operator}`} readOnly={still} value={operator.value} options={operators} onChange={(next) => next && onChange({ ...item, operator: next }, "pick")} />
      {operator.bare ? <span /> : field.type === "number" ? (
        <NumberField size="sm" aria-label={`${name}：${words.value}`} readOnly={still} value={typeof item.value === "number" ? item.value : null} onChange={(next, { reason }) => onChange({ ...item, value: next }, reason)} />
      ) : field.type === "choice" ? (
        <Select size="sm" aria-label={`${name}：${words.value}`} readOnly={still} value={typeof item.value === "string" && item.value ? item.value : null} options={field.options} onChange={(next) => onChange({ ...item, value: next }, "pick")} />
      ) : field.type === "choices" ? (
        <MultiSelect size="sm" aria-label={`${name}：${words.value}`} readOnly={still} visible={2} value={Array.isArray(item.value) ? (item.value as string[]) : []} options={field.options} onChange={(next, { reason }) => onChange({ ...item, value: next }, reason)} />
      ) : (
        <TextField size="sm" aria-label={`${name}：${words.value}`} readOnly={still} value={typeof item.value === "string" ? item.value : ""} placeholder={words.value} onChange={(next, { reason }) => onChange({ ...item, value: next }, reason)} />
      )}
      {still ? null : <IconButton size="xs" icon="close" label={words.removeItem(name)} onClick={() => onChange(null, "remove")} />}
    </div>
  );
}
