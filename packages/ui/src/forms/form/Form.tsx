import type { RootProps } from "../../foundation/utils.ts";
import { createContext, useContext, useEffect, useInsertionEffect, useRef, useState, useSyncExternalStore } from "react";
import type { ReactNode } from "react";
import { Spinner } from "../../foundation/spinner.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { Button, TextButton } from "../../foundation/button.tsx";
import { cx, mod, sameValue, useEvent } from "../core/base.ts";
import type { ChangeMeta, Size } from "../core/base.ts";
import { FormsProvider, useWords } from "../core/words.tsx";
import { Field } from "../field/Field.tsx";
import type { FieldProps } from "../field/Field.tsx";
import { readPath } from "./paths.ts";
import type { Path, PathValue } from "./paths.ts";
import { isBlank, messageIn } from "./rules.ts";
import { FormStore } from "./store.ts";
import type { FormOptions, FormState } from "./store.ts";
import "../styles/base.css";
import "../styles/field.css";

/** 建一张表单。返回的对象身份不变，订阅哪一格就只在哪一格变化时重画。 */
export function useForm<T extends object>(options: FormOptions<T>): FormStore<T> {
  const [form] = useState(() => new FormStore<T>(options));
  useInsertionEffect(() => {
    form.options = options;
  });
  return form;
}

/** 取表单状态里的一小块，只有这一块变了才重画。 */
export function useFormState<T extends object, R>(form: FormStore<T>, pick: (state: FormState<T>) => R): R {
  const last = useRef<{ value: R } | null>(null);
  const read = () => {
    const value = pick(form.state);
    if (last.current && sameValue(last.current.value, value)) return last.current.value;
    last.current = { value };
    return value;
  };
  return useSyncExternalStore(form.subscribe, read, read);
}

const Current = createContext<FormStore<any> | null>(null);

export interface FormProps<T extends object> extends Pick<RootProps, "className" | "style"> {
  form: FormStore<T>;
  /** 提交成功之后 */
  onSaved?: (values: T) => void;
  /** Ctrl/⌘ + S 提交，设置页常用 */
  saveKey?: boolean;
  size?: Size;
  disabled?: boolean;
  "aria-label"?: string;
  children: ReactNode;
}

export function Form<T extends object>({ form, onSaved, saveKey, className, children, style, ...rest }: FormProps<T>) {
  const submit = useEvent(async () => {
    const values = form.state.values;
    if (await form.submit()) onSaved?.(values);
  });
  const { size, disabled } = rest;
  return (
    <form style={style}
      noValidate
      ref={(node) => {
        form.root = node;
      }}
      aria-label={rest["aria-label"]}
      data-size={size}
      className={cx("du-forms-form", className)}
      onSubmit={(event) => {
        event.preventDefault();
        event.stopPropagation();
        void submit();
      }}
      onReset={(event) => {
        event.preventDefault();
        form.reset();
      }}
      onKeyDown={(event) => {
        if (saveKey && mod(event) && !event.shiftKey && !event.altKey && event.key.toLowerCase() === "s") {
          event.preventDefault();
          if (form.state.dirty) void submit();
        }
      }}
    >
      <FormsProvider size={size} disabled={disabled}>
        <Current.Provider value={form}>{children}</Current.Provider>
      </FormsProvider>
    </form>
  );
}

export interface BoundField<V> {
  path: string;
  value: V;
  set: (value: V) => void;
  error: string[];
  warning: string | undefined;
  touched: boolean;
  dirty: boolean;
  checking: boolean;
  /** 铺到收 value / onValueChange 的控件上 */
  bind: { value: V; onChange: (value: V, meta?: ChangeMeta) => void };
  /** 铺到 Checkbox、Switch 上 */
  check: { checked: boolean; onChange: (checked: boolean) => void };
}

export function useFormField<T extends object, P extends Path<T>>(form: FormStore<T>, path: P): BoundField<PathValue<T, P>> {
  type V = PathValue<T, P>;
  const words = useWords();
  const state = useFormState(form, (now) => ({
    value: readPath(now.values, path) as V,
    issues: now.issues[path] ?? [],
    touched: path in now.touched,
    checking: path in now.checking,
  }));
  const set = useEvent((value: V) => form.set(path, value));
  return {
    path,
    value: state.value,
    set,
    error: state.issues.filter((issue) => issue.level === "error").map((issue) => messageIn(issue.message, words)),
    warning: state.issues.filter((issue) => issue.level === "warning").map((issue) => messageIn(issue.message, words))[0],
    touched: state.touched,
    dirty: form.isDirty(path),
    checking: state.checking,
    bind: { value: state.value, onChange: set },
    check: { checked: Boolean(state.value), onChange: set as unknown as (checked: boolean) => void },
  };
}

export interface FormFieldProps<T extends object, P extends Path<T>>
  extends Omit<FieldProps, "children" | "error" | "warning" | "busy" | "path" | "success">, Pick<RootProps, "style" | "ref"> {
  form: FormStore<T>;
  name: P;
  /** 检查通过、且这一格填过之后显示的一句话 */
  success?: ReactNode | ((value: PathValue<T, P>) => ReactNode);
  children: (field: BoundField<PathValue<T, P>>) => ReactNode;
}

/** 表单里的一格：把值、错误、检查中的状态接到里面的控件上。 */
export function FormField<T extends object, P extends Path<T>>({ form, name, success, children, style, ref, ...rest }: FormFieldProps<T, P>) {
  const field = useFormField(form, name);
  const label = typeof rest.label === "string" ? rest.label : "";
  useEffect(() => {
    form.labels.set(name, label);
    return () => {
      form.labels.delete(name);
    };
  }, [form, name, label]);
  const good = field.touched && !field.error.length && !field.warning && !field.checking && !isBlank(field.value)
    ? typeof success === "function" ? success(field.value) : success
    : undefined;
  return (
    // 焦点离开整格（连同它的下拉层）才算填完
    <div style={style} ref={ref}
      className="du-forms-bare"
      onBlur={(event) => {
        if (!event.currentTarget.contains(event.relatedTarget)) form.leave(name);
      }}
    >
      <Field {...rest} path={name} error={field.error} warning={field.warning} busy={field.checking} success={good}>
        {children(field)}
      </Field>
    </div>
  );
}

export interface FormListItem {
  key: string;
  index: number;
  path: string;
}

export interface FormListActions<Item> {
  items: FormListItem[];
  add: (item: Item, at?: number) => void;
  remove: (at: number) => void;
  move: (from: number, to: number) => void;
}

export interface FormListProps<T extends object, P extends Path<T>> {
  form: FormStore<T>;
  name: P;
  children: (list: FormListActions<PathValue<T, P> extends readonly (infer Item)[] ? Item : never>) => ReactNode;
}

/** 表单里可增减的一段。每一项有稳定的 key，错误跟着内容走。 */
export function FormList<T extends object, P extends Path<T>>({ form, name, children }: FormListProps<T, P>) {
  const keys = useFormState(form, () => form.keysOf(name));
  return children({
    items: keys.map((key, index) => ({ key, index, path: `${name}.${index}` })),
    add: (item, at) => form.insert(name, item, at),
    remove: (at) => form.removeAt(name, at),
    move: (from, to) => form.move(name, from, to),
  });
}

export interface FormIssuesProps<T extends object> extends RootProps {
  form: FormStore<T>;
}

/** 提交后还有错时的汇总。点一条就到那一格。改好一条少一条，全好了自己消失。 */
export function FormIssues<T extends object>({ form, className, style, ref }: FormIssuesProps<T>) {
  const words = useWords();
  const shown = useFormState(form, (state) => state.attempts > 0 || state.failure !== null);
  const failure = useFormState(form, (state) => state.failure);
  useFormState(form, (state) => state.issues);
  const errors = shown ? form.errors() : [];
  if (!shown || (!errors.length && failure === null)) return null;
  return (
    <div style={style} ref={ref} role="alert" className={cx("du-forms-issues", className)}>
      <Icon name="alert" size="lg" />
      <div>
        <strong>{failure !== null ? failure || words.submitFailed : words.errorCount(errors.length)}</strong>
        {errors.length ? (
          <ul>
            {errors.map(({ path, label, message }) => (
              <li key={path}>
                <TextButton onClick={() => form.focus(path)}>
                  {label ? <b>{label}</b> : null}
                  <span>{messageIn(message, words)}</span>
                </TextButton>
              </li>
            ))}
          </ul>
        ) : null}
      </div>
    </div>
  );
}

export interface FormBarProps<T extends object> extends RootProps {
  form: FormStore<T>;
  /** 提交按钮上的字 */
  submitLabel?: string;
  discardLabel?: string;
  /** 没有改动时也能提交（新建类表单） */
  always?: boolean;
  /** 贴在滚动区底部 */
  sticky?: boolean;
  children?: ReactNode;
}

/** 表单的收尾：左边说现在什么情况，右边是放弃与提交。 */
export function FormBar<T extends object>({ form, submitLabel, discardLabel, always, sticky, className, children, style, ref }: FormBarProps<T>) {
  const words = useWords();
  const { dirty, submitting, saved } = useFormState(form, (state) => ({
    dirty: state.dirty, submitting: state.submitting, saved: state.saved,
  }));
  return (
    <div style={style} ref={ref} className={cx("du-forms-bar", sticky && "is-sticky", className)}>
      <div className="du-forms-bar-state" role="status">
        {submitting ? (
          <><Spinner size="sm" />{words.saving}</>
        ) : saved ? (
          <span className="is-good"><Icon name="check" size="sm" />{words.saved}</span>
        ) : dirty ? (
          <><i className="du-forms-dot" />{words.unsaved}</>
        ) : null}
      </div>
      {children}
      <Button disabled={!dirty || submitting} onClick={() => form.reset()}>
        {discardLabel ?? words.discard}
      </Button>
      {/* 不用 disabled：提交途中按钮不该把键盘焦点弄丢 */}
      <Button type="submit" variant="solid" busy={submitting} aria-disabled={(!always && !dirty) || undefined}>{submitLabel ?? words.save}</Button>
    </div>
  );
}

export function useCurrentForm<T extends object>(): FormStore<T> | null {
  return useContext(Current) as FormStore<T> | null;
}
