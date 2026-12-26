import { CheckInput } from "../../foundation/check.tsx";
import type { Leading } from "../article/article.tsx";
import type { Measure } from "../article/article.tsx";
import type { Typeface } from "../article/article.tsx";
import type { HTMLAttributes, ReactNode } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { clamp, cx, type RootProps } from "../../foundation/utils.ts";
import type { ArticleLook } from "../article/article.tsx";
import { useDocumentWords } from "../words.tsx";
import { Segments } from "../../foundation/segments.tsx";
import "./settings.css";

/** 读者自己的习惯。应用存下来，下次原样给回。 */
export interface ReadingPreferences extends Required<Omit<ArticleLook, "scale" | "titles">> {
  scale: number;
  /** scroll 上下滚动，paged 一页一页翻。 */
  mode: "scroll" | "paged";
}

export const defaultReading: ReadingPreferences = {
  scale: 1, measure: "normal", typeface: "sans", leading: "normal", indent: false, justify: false, mode: "scroll",
};

export const textScales: readonly number[] = [0.8, 0.875, 0.94, 1, 1.0625, 1.125, 1.25, 1.375, 1.5, 1.75, 2];

/** 字号走一档。 */
export function stepText(scale: number, by: 1 | -1): number {
  const at = textScales.reduce((best, step, index) => (Math.abs(step - scale) < Math.abs(textScales[best] - scale) ? index : best), 0);
  return textScales[clamp(at + by, 0, textScales.length - 1)];
}

export interface ReadingSettingsProps extends Omit<HTMLAttributes<HTMLDivElement>, "onChange">, Pick<RootProps, "ref"> {
  value: ReadingPreferences;
  onChange: (value: ReadingPreferences) => void;
  /** 能不能翻页看。 */
  paged?: boolean;
}

/** 字号、字体、行宽、行距和翻阅方式。改一项马上看到。 */
export function ReadingSettings({ value, onChange, paged = true, className, ref, ...rest }: ReadingSettingsProps) {
  const words = useDocumentWords();
  const set = <K extends keyof ReadingPreferences>(key: K, next: ReadingPreferences[K]) => onChange({ ...value, [key]: next });
  const line = (label: string, control: ReactNode) => <div className="du-documents-settings-line"><span aria-hidden="true">{label}</span>{control}</div>;
  const plain = (Object.keys(defaultReading) as (keyof ReadingPreferences)[]).every((key) => value[key] === defaultReading[key]);
  return (
    <div ref={ref} role="group" aria-label={words.reading} {...rest} className={cx("du-documents-settings", className)}>
      {line(words.textSize, (
        <div role="group" aria-label={words.textSize} className="du-documents-settings-size">
          <IconButton size="sm" icon="minus" label={words.smaller} hint={false} disabled={value.scale <= textScales[0]} onClick={() => set("scale", stepText(value.scale, -1))} />
          <output>{Math.round(value.scale * 16)}</output>
          <IconButton size="sm" icon="plus" label={words.larger} hint={false} disabled={value.scale >= textScales[textScales.length - 1]} onClick={() => set("scale", stepText(value.scale, 1))} />
        </div>
      ))}
      {line(words.typeface, <Segments<Typeface> size="sm" label={words.typeface} value={value.typeface} onChange={(next) => set("typeface", next)}
        options={[{ value: "sans", label: words.sans }, { value: "serif", label: words.serif, content: <span className="du-documents-settings-serif">{words.serif}</span> }]} />)}
      {line(words.measure, <Segments<Measure> size="sm" label={words.measure} value={value.measure} onChange={(next) => set("measure", next)}
        options={[{ value: "narrow", label: words.narrow }, { value: "normal", label: words.normal }, { value: "wide", label: words.wide }]} />)}
      {line(words.leading, <Segments<Leading> size="sm" label={words.leading} value={value.leading} onChange={(next) => set("leading", next)}
        options={[{ value: "tight", label: words.tight }, { value: "normal", label: words.normal }, { value: "loose", label: words.loose }]} />)}
      {paged && line(words.mode, <Segments<ReadingPreferences["mode"]> size="sm" label={words.mode} value={value.mode} onChange={(next) => set("mode", next)}
        options={[{ value: "scroll", label: words.modeScroll }, { value: "paged", label: words.modePaged }]} />)}
      <div className="du-documents-settings-checks">
        <label><CheckInput checked={value.indent} onChange={(on) => set("indent", on)} />{words.indent}</label>
        <label><CheckInput checked={value.justify} onChange={(on) => set("justify", on)} />{words.justify}</label>
      </div>
      <Button size="xs" variant="ghost" icon="undo" disabled={plain} onClick={() => onChange(defaultReading)}>{words.restore}</Button>
    </div>
  );
}
