import type { RootProps } from "../../foundation/utils.ts";
import { createContext, useContext, useId, useMemo } from "react";
import type { ReactNode } from "react";
import { Spinner } from "../../foundation/Spinner.tsx";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { cx } from "../core/base.ts";
import type { Size } from "../core/base.ts";
import { useFormsSettings, useWords } from "../core/words.tsx";
import "../styles/base.css";
import "../styles/field.css";

export type Tone = "danger" | "warning" | "success";

interface FieldState {
  controlId?: string;
  labelId?: string;
  describedBy?: string;
  size?: Size;
  disabled?: boolean;
  readOnly?: boolean;
  required?: boolean;
  tone?: Tone;
  busy?: boolean;
}

const Context = createContext<FieldState>({});

/** 每个控件都收这几样。写在控件上的优先，其次是外面的 Field，最后是 FormsProvider。 */
export interface ControlProps {
  id?: string;
  size?: Size;
  disabled?: boolean;
  readOnly?: boolean;
  required?: boolean;
  invalid?: boolean;
  "aria-label"?: string;
  "aria-labelledby"?: string;
  "aria-describedby"?: string;
}

export interface Control {
  id: string;
  size: Size;
  disabled: boolean;
  readOnly: boolean;
  required: boolean;
  tone: Tone | undefined;
  invalid: boolean;
  busy: boolean;
  /** 直接铺到能被 label 指到的元素上（input、button、textarea） */
  native: {
    id: string;
    "aria-label"?: string;
    "aria-labelledby"?: string;
    "aria-describedby"?: string;
    "aria-invalid"?: true;
  };
  /** 铺到 div 之类的元素上：名字要靠 aria-labelledby */
  region: Control["native"];
}

export function useControl(props: ControlProps): Control {
  const field = useContext(Context);
  const settings = useFormsSettings();
  const own = useId();
  // 自带名字的控件是组合输入里的一格，不占用 Field 的编号
  const main = !props["aria-label"] && !props["aria-labelledby"];
  const id = props.id ?? (main ? field.controlId : undefined) ?? own;
  const tone = props.invalid ? "danger" : props.invalid === false ? undefined : field.tone;
  const describedBy = [props["aria-describedby"], field.describedBy].filter(Boolean).join(" ") || undefined;
  const shared = {
    id,
    "aria-describedby": describedBy,
    "aria-invalid": tone === "danger" ? (true as const) : undefined,
  };
  return {
    id,
    size: props.size ?? field.size ?? settings.size,
    disabled: props.disabled ?? field.disabled ?? settings.disabled,
    readOnly: props.readOnly ?? field.readOnly ?? false,
    required: props.required ?? field.required ?? false,
    tone,
    invalid: tone === "danger",
    busy: field.busy ?? false,
    native: { ...shared, "aria-label": props["aria-label"], "aria-labelledby": props["aria-labelledby"] },
    region: {
      ...shared,
      "aria-label": props["aria-label"],
      "aria-labelledby": props["aria-labelledby"] ?? (main ? field.labelId : undefined),
    },
  };
}

/** 一组控件共用一个 Field 时，里面的每一个不再争同一个编号和同一句说明。 */
export function FieldInside({ children }: { children: ReactNode }) {
  const outer = useContext(Context);
  const value = useMemo<FieldState>(
    () => ({ size: outer.size, disabled: outer.disabled, readOnly: outer.readOnly }),
    [outer.size, outer.disabled, outer.readOnly],
  );
  return <Context.Provider value={value}>{children}</Context.Provider>;
}

const noteIcon = { danger: "alert", warning: "warning", success: "success" } as const satisfies Record<Tone, IconName>;

/** 控件下面的那一句：出错、提醒、通过各带记号，没有语气的只是一句提示。 */
export function FieldNote({ id, tone, busy, lines }: { id?: string; tone?: Tone | undefined; busy?: boolean | undefined; lines: readonly ReactNode[] }) {
  const words = useWords();
  return (
    <div id={id} className="du-forms-note" data-tone={busy ? undefined : tone} aria-live="polite">
      {busy ? <span className="du-forms-note-line"><Spinner size="sm" />{words.checking}</span>
        : lines.map((line, at) => (tone ? <span key={at} className="du-forms-note-line"><Icon name={noteIcon[tone]} size="sm" /><span>{line}</span></span> : <span key={at} className="du-forms-hint">{line}</span>))}
    </div>
  );
}

export interface FieldProps extends RootProps {
  label?: ReactNode;
  /** 标签下面的一句说明：填之前要知道的 */
  description?: ReactNode;
  /** 控件下面的一句提示：有错误时让位给错误 */
  help?: ReactNode;
  error?: ReactNode | readonly string[];
  warning?: ReactNode;
  success?: ReactNode;
  required?: boolean;
  optional?: boolean;
  disabled?: boolean;
  readOnly?: boolean;
  size?: Size;
  /** 正在检查：提示行改成“正在检查…” */
  busy?: boolean;
  /** 标签右侧的动作或链接 */
  actions?: ReactNode;
  /** stack 上下排，row 左右排（设置页），窄了自动变回上下排 */
  layout?: "stack" | "row";
  /** 里面是一组控件（单选、复选、滑块组）：标签不再指向单个输入 */
  group?: boolean;
  id?: string;
  /** 表单里的路径，错误汇总靠它找到这里 */
  path?: string;
  /** 里面是原生输入时写成函数，把收到的几样交给它，标签和说明就接上了 */
  children: ReactNode | ((native: Control["native"]) => ReactNode);
}

export function Field({
  label, description, help, error, warning, success, required, optional, disabled, readOnly, size, busy, actions,
  layout = "stack", group, id, className, path, children, style, ref,
}: FieldProps) {
  const base = useId();
  const words = useWords();
  const outer = useContext(Context);
  const controlId = id ?? `${base}-c`;
  const labelId = `${base}-l`;
  const aboutId = `${base}-d`;
  const noteId = `${base}-n`;

  const errors = Array.isArray(error) ? error.filter(Boolean) : error ? [error as ReactNode] : [];
  const tone: Tone | undefined = errors.length ? "danger" : warning ? "warning" : success ? "success" : undefined;
  const note = errors.length || busy || warning || success || help;
  const describedBy = [description ? aboutId : "", note ? noteId : ""].filter(Boolean).join(" ") || undefined;

  const state = useMemo<FieldState>(() => ({
    controlId, labelId: label ? labelId : undefined, describedBy, tone, busy,
    size: size ?? outer.size,
    disabled: disabled ?? outer.disabled,
    readOnly: readOnly ?? outer.readOnly,
    required,
  }), [controlId, labelId, label, describedBy, tone, busy, size, disabled, readOnly, required, outer.size, outer.disabled, outer.readOnly]);

  const Label = group ? "div" : "label";
  return (
    <div style={style} ref={ref}
      className={cx("du-forms-field", layout === "row" && "is-row", state.disabled && "is-disabled", className)}
      data-size={state.size}
      data-field-path={path}
      role={group ? "group" : undefined}
      aria-labelledby={group && label ? labelId : undefined}
      aria-describedby={group ? describedBy : undefined}
    >
      {label || description ? (
        <div className="du-forms-field-head">
          {label ? (
            <div className="du-forms-field-line">
              <Label
                id={labelId}
                htmlFor={group ? undefined : controlId}
                className="du-forms-label"
                onClick={(event) => {
                  // 富文本之类不是原生输入，浏览器不会替它们把焦点送过去
                  const target = document.getElementById(controlId);
                  if (!group && target && !target.matches("input,button,textarea,select")) {
                    event.preventDefault();
                    target.focus();
                  }
                }}
              >
                {label}
                {required ? <span className="du-forms-star" title={words.required} aria-hidden="true">*</span> : null}
              </Label>
              {optional ? <span className="du-forms-optional">{words.optional}</span> : null}
              {actions ? <span className="du-forms-field-action">{actions}</span> : null}
            </div>
          ) : null}
          {description ? <div id={aboutId} className="du-forms-about">{description}</div> : null}
        </div>
      ) : null}
      <div className="du-forms-field-body">
        <Context.Provider value={state}>
          {typeof children === "function" ? children({ id: controlId, "aria-describedby": describedBy, ...(errors.length ? { "aria-invalid": true } : {}) }) : children}
        </Context.Provider>
        <FieldNote id={noteId} tone={tone} busy={busy} lines={errors.length ? errors : [warning || success || help].filter(Boolean)} />
      </div>
    </div>
  );
}

export interface FieldGroupProps extends RootProps<HTMLElement> {
  title?: ReactNode;
  description?: ReactNode;
  actions?: ReactNode;
  /** 整组停用，里面每个控件都跟着停用 */
  disabled?: boolean;
  /** 一行放几列；放不下时自动减少 */
  columns?: 1 | 2 | 3;
  children: ReactNode;
}

/** 表单里的一段：一个标题，几行字段。 */
export function FieldGroup({ title, description, actions, disabled, columns = 1, className, children, style, ref }: FieldGroupProps) {
  const base = useId();
  const outer = useContext(Context);
  const state = useMemo<FieldState>(
    () => ({ size: outer.size, disabled: disabled ?? outer.disabled, readOnly: outer.readOnly }),
    [outer.size, outer.disabled, outer.readOnly, disabled],
  );
  return (
    <section style={style} ref={ref}
      className={cx("du-forms-group", className)}
      role="group"
      aria-labelledby={title ? `${base}-t` : undefined}
      aria-describedby={description ? `${base}-d` : undefined}
      aria-disabled={state.disabled || undefined}
    >
      {title || description || actions ? (
        <header className="du-forms-group-head">
          <div>
            {title ? <h3 id={`${base}-t`} className="du-forms-group-title">{title}</h3> : null}
            {description ? <p id={`${base}-d`} className="du-forms-about">{description}</p> : null}
          </div>
          {actions}
        </header>
      ) : null}
      <Context.Provider value={state}>
        <div className="du-forms-group-body" data-columns={columns}>{children}</div>
      </Context.Provider>
    </section>
  );
}
