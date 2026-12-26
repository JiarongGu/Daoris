// 按宿主给的说明画表单。登录方法、连接器、新建组织都走这里，不必为每家写页面。
import { useMergedRef } from "../../foundation/hooks.ts";
import { useMemo, useRef, useState, type ComponentType, type ReactNode } from "react";
import { reasonOf, type RootProps, cx } from "../../foundation/utils.ts";
import { checkFields, givenValues, isPairs, shownFields, startingValues, type FieldMessages } from "../core/fields.ts";
import type { FieldSpec, FieldValues, Pair } from "../core/types.ts";
import { useAccessWords } from "../Settings.tsx";
import { SecretField, type SecretFieldProps } from "./Secret.tsx";
import { ManagedMark } from "./Bits.tsx";
import { Button, Dialog, DialogClose, Disclosure, Field, IconButton, InlineMessage, NumberField, Select, Switch, TextArea, TextField } from "./shared.ts";
import "../styles/base.css";

export interface FieldEditorProps {
  field: FieldSpec;
  value: unknown;
  onChange: (value: unknown) => void;
  disabled?: boolean;
}

export interface ConfigForm {
  fields: readonly FieldSpec[];
  values: FieldValues;
  /** 该显示的问题：动过的格子，或者交过一次之后全部。 */
  problems: Readonly<Record<string, string>>;
  dirty: boolean;
  set: (id: string, value: unknown) => void;
  touch: (id: string) => void;
  /** 都合格才执行，并把整理好的值给它；不合格就标出来，焦点去第一处。 */
  submit: (then: (values: FieldValues) => void) => void;
  reset: () => void;
}

export interface ConfigFormOptions {
  fields: readonly FieldSpec[];
  /** 起点。宿主保存后给新的，草稿就回到它。 */
  initial?: FieldValues;
  /** 由外面保管草稿时给这两个。 */
  values?: FieldValues;
  onChange?: (values: FieldValues) => void;
}

export function useConfigForm({ fields, initial, values: held, onChange }: ConfigFormOptions): ConfigForm {
  const words = useAccessWords().fields;
  const start = useMemo(() => startingValues(fields, initial), [fields, initial]);
  const [own, setOwn] = useState(start), [touched, setTouched] = useState<ReadonlySet<string>>(new Set()), [tried, setTried] = useState(false);
  const values = useMemo(() => (held ? { ...start, ...held } : own), [held, start, own]);
  const latest = useRef(values);
  latest.current = values;
  const all = checkFields(fields, values, words satisfies FieldMessages);
  const change = (next: FieldValues) => { latest.current = next; if (!held) setOwn(next); onChange?.(next); };
  return {
    fields, values,
    problems: tried ? all : Object.fromEntries(Object.entries(all).filter(([id]) => touched.has(id))),
    dirty: Object.keys({ ...start, ...values }).some((id) => JSON.stringify(values[id]) !== JSON.stringify(start[id])),
    set: (id, value) => change({ ...latest.current, [id]: value }),
    touch: (id) => setTouched((was) => (was.has(id) ? was : new Set([...was, id]))),
    submit: (then) => {
      const found = Object.keys(checkFields(fields, latest.current, words));
      setTried(found.length > 0);
      if (!found.length) return then(givenValues(fields, latest.current));
      requestAnimationFrame(() => document.querySelector<HTMLElement>(`[data-config-field="${CSS.escape(found[0]!)}"] :is(input, textarea, button, select)`)?.focus());
    },
    reset: () => { change(start); setTouched(new Set()); setTried(false); },
  };
}

export interface ConfigFieldsProps extends RootProps {
  form: ConfigForm;
  disabled?: boolean;
  recognize?: SecretFieldProps["recognize"];
  /** 内置以外的种类，按 kind 找。 */
  renderers?: Readonly<Record<string, ComponentType<FieldEditorProps>>>;
}

export function ConfigFields({ form, disabled, recognize, renderers, className, style, ref }: ConfigFieldsProps) {
  const words = useAccessWords().fields, shown = shownFields(form.fields, form.values);
  const draw = (field: FieldSpec) => {
    const { id, managed } = field, off = disabled || !!managed, onChange = (value: unknown) => form.set(id, value);
    const plain = field.kind === "switch", several = field.kind === "pairs";
    const body = <Editor field={field} value={form.values[id]} onChange={onChange} disabled={off} recognize={recognize} custom={renderers?.[field.kind ?? ""]} />;
    return (
      <div key={id} data-config-field={id} onBlur={(event) => {
        // 正要去按按钮时先不标：错误一出来，按钮往下挪，这一下就按空了。交的时候反正会全部检查。
        if (!event.currentTarget.contains(event.relatedTarget) && !event.relatedTarget?.closest("button")) form.touch(id);
      }}>
        {plain ? body : (
          <Field label={field.label} description={field.description} help={field.hint} error={form.problems[id]} required={field.required} disabled={off} group={several} actions={managed && <ManagedMark managed={managed} />}>{body}</Field>
        )}
        {plain && managed && <ManagedMark managed={managed} />}
      </div>
    );
  };
  const more = shown.filter((field) => field.advanced), wrong = more.some((field) => form.problems[field.id]);
  const [open, setOpen] = useState(false);
  // 里面有问题就打开，不然人找不到错在哪；改好之后也不合上，免得正打着字格子没了。
  if (wrong && !open) setOpen(true);
  return (
    <div style={style} ref={ref} className={cx("du-identity-fields", className)}>
      {shown.filter((field) => !field.advanced).map(draw)}
      {more.length > 0 && <Disclosure title={words.advanced} open={open} onOpenChange={setOpen}><div className="du-identity-fields">{more.map(draw)}</div></Disclosure>}
    </div>
  );
}

function Editor({ field, value, onChange, disabled, recognize, custom: Custom }: FieldEditorProps & { recognize?: SecretFieldProps["recognize"]; custom?: ComponentType<FieldEditorProps> }) {
  const text = typeof value === "string" ? value : "";
  if (Custom) return <Custom field={field} value={value} onChange={onChange} disabled={disabled} />;
  switch (field.kind) {
    case "secret": return <SecretField value={value as string | undefined} onChange={onChange} saved={field.saved} store={field.store} placeholder={field.placeholder} disabled={disabled} recognize={recognize} />;
    case "number": return <NumberField value={typeof value === "number" ? value : null} onChange={(next: number | null) => onChange(next ?? undefined)} min={field.min} max={field.max} />;
    case "choice": return <Select options={field.options ?? []} value={text || null} onChange={(next: string | null) => onChange(next ?? undefined)} placeholder={field.placeholder} disabled={disabled} />;
    case "switch": return <Switch label={field.label} description={field.description} checked={value === true} onChange={onChange} disabled={disabled} side />;
    case "area": return <TextArea value={text} onChange={onChange} placeholder={field.placeholder} />;
    case "lines": return <TextArea value={Array.isArray(value) ? value.join("\n") : ""} placeholder={field.placeholder} code
      onChange={(next: string) => onChange(next === "" ? [] : next.split("\n"))} />;
    case "pairs": return <PairsField value={isPairs(value) ? value : []} onChange={onChange} disabled={disabled} />;
    default: return <TextField value={text} onChange={onChange} placeholder={field.placeholder} suffix={field.unit} inputMode={field.kind === "url" ? "url" : undefined} spellCheck={false} autoComplete="off" />;
  }
}

/** 把整段 名称=值 或 名称: 值 拆成几行。像密钥的名字自动隐藏。 */
export function readPairs(text: string): Pair[] {
  return text.split(/\r?\n/u).flatMap((line) => {
    const found = /^\s*(?:export\s+)?([^=:\s#][^=:]*?)\s*[=:]\s*(.*?)\s*$/u.exec(line);
    // 网址也有冒号，它不是一行名称与值。
    return found && !found[2]!.startsWith("//") ? [{ name: found[1]!, value: found[2]!.replace(/^(["'])(.*)\1$/u, "$2"), ...(/key|token|secret|password|authorization|cookie/iu.test(found[1]!) ? { secret: true } : {}) }] : [];
  });
}

/** 名称与值，用于请求头和环境变量。可以一次粘贴多行；隐藏的值存好后不再给出原文。 */
export function PairsField({ value, onChange, disabled, className, style, ref }: { value: readonly Pair[]; onChange: (value: readonly Pair[]) => void; disabled?: boolean } & RootProps) {
  const words = useAccessWords().fields, list = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(list, ref);
  const put = (at: number, change: Partial<Pair>) => onChange(value.map((pair, index) => (index === at ? { ...pair, ...change } : pair)));
  const focus = (at: number) => requestAnimationFrame(() => {
    const rows = list.current?.querySelectorAll<HTMLElement>("[data-pair] input");
    (rows?.[Math.min(at * 2, (rows.length || 1) - 2)] ?? list.current?.querySelector<HTMLElement>("[data-add]"))?.focus();
  });
  return (
    <div style={style} className={cx("du-identity-pairs", className)} ref={outer}>
      {value.map((pair, at) => {
        const kept = pair.secret && pair.value === undefined;
        return (
          <div key={at} data-pair="">
            <TextField aria-label={words.pairName(at + 1)} value={pair.name} placeholder={words.name} disabled={disabled} spellCheck={false} onChange={(name: string) => put(at, { name })}
              onPaste={(event) => {
                const found = readPairs(event.clipboardData.getData("text"));
                if (!found.length || pair.name) return;
                event.preventDefault();
                onChange([...value.slice(0, at), ...found, ...value.slice(at + 1)]);
              }} />
            <TextField aria-label={words.pairValue(pair.name || String(at + 1))} type={pair.secret ? "password" : "text"} value={pair.value ?? ""} placeholder={kept ? words.kept : words.value} disabled={disabled} spellCheck={false}
              autoComplete="off" onChange={(next: string) => put(at, { value: next })} />
            <IconButton icon={pair.secret ? "lock" : "unlock"} size="sm" label={words.hide} pressed={!!pair.secret} disabled={disabled} disabledReason={kept ? words.hiddenStays : undefined}
              onClick={() => put(at, { secret: !pair.secret })} />
            <IconButton icon="close" size="sm" label={words.dropPair(pair.name || String(at + 1))} disabled={disabled} onClick={() => { onChange(value.filter((_, index) => index !== at)); focus(at); }} />
          </div>
        );
      })}
      <Button size="sm" variant="ghost" icon="plus" data-add="" disabled={disabled} onClick={() => { onChange([...value, { name: "", value: "" }]); focus(value.length); }}>{words.addPair}</Button>
    </div>
  );
}

export interface FormDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: ReactNode;
  description?: ReactNode;
  fields: readonly FieldSpec[];
  submitLabel: string;
  /** 返回 Promise 时窗口留着，失败把原因写在下面，填过的都还在。 */
  onSubmit: (values: FieldValues) => unknown;
  recognize?: SecretFieldProps["recognize"];
  children?: ReactNode;
}

/** 只问几格就完的小窗口。 */
export function FormDialog(props: FormDialogProps) {
  // 每次打开都是新的一份，不留上次填的密钥。
  const [round, setRound] = useState(0), [was, setWas] = useState(props.open);
  if (was !== props.open) { setWas(props.open); if (props.open) setRound(round + 1); }
  return <FormSheet key={round} {...props} />;
}

function FormSheet({ open, onOpenChange, title, description, fields, submitLabel, onSubmit, recognize, children }: FormDialogProps) {
  const words = useAccessWords(), form = useConfigForm({ fields }), [busy, setBusy] = useState(false), [problem, setProblem] = useState<string>();
  const send = (values: FieldValues) => {
    setProblem(undefined);
    setBusy(true);
    // 放进 async 里，当场抛出的错误和拒绝的 Promise 走同一条路。
    void (async () => onSubmit(values))().then(() => { setBusy(false); onOpenChange(false); }, (error: unknown) => { setBusy(false); setProblem(reasonOf(error, words.failed)); });
  };
  return (
    <Dialog open={open} onOpenChange={onOpenChange} title={title} description={description} width="sm" busy={busy} onSubmit={() => form.submit(send)}
      footer={<><DialogClose><Button disabled={busy}>{words.common.cancel}</Button></DialogClose><Button type="submit" variant="solid" busy={busy}>{submitLabel}</Button></>}>
      <div className="du-identity-fields">
        {children}
        <ConfigFields form={form} disabled={busy} recognize={recognize} />
        {problem && <InlineMessage tone="danger">{problem}</InlineMessage>}
      </div>
    </Dialog>
  );
}
