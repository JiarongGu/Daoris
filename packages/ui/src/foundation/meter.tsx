import { formatShare } from "./format.ts";
import { cx, type Tone, type RootProps } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./meter.css";

export interface MeterTrackProps extends RootProps<HTMLSpanElement> {
  /** 必填，读屏的名字。 */
  label: string;
  /** 占全部的几成，1 是占满。超过 1 照实传，末端会立起一道。不知道就不给：画成斜纹，读屏听到的是 text，不是零。 */
  share?: number | undefined;
  /** 读屏听到的数目，默认写成百分数。没有读数时说明没有读数。 */
  text?: string | undefined;
  tone?: Tone;
  /** 同一条上的第二个读数，画成竖线，例如时间过去了几成。 */
  mark?: { at: number; label?: string } | undefined;
  /** 已经结束的那一段留下的读数。长度还在，看得出不是现在的。 */
  past?: boolean;
  size?: "sm" | "md" | "lg";
}

/** 占了多少，一条。额度、上下文、存储和内存都用它，所以没有读数、零、超出和过期在哪里都是同一个样子。 */
export function MeterTrack({ label, share, text, tone = "accent", mark, past, size = "md", className, style, ref }: MeterTrackProps) {
  const { locale } = useWords();
  const known = share !== undefined && Number.isFinite(share), part = known ? Math.min(1, Math.max(0, share)) : 0;
  const said = [text ?? (known ? formatShare(share, locale) : undefined), mark?.label].filter(Boolean).join(" · ");
  return (
    <span style={style} ref={ref} {...(known ? { role: "meter", "aria-label": label, "aria-valuemin": 0, "aria-valuemax": 100, "aria-valuenow": Math.round(part * 1000) / 10, "aria-valuetext": said } : { role: "img", "aria-label": [label, said].filter(Boolean).join(" · ") })}
      className={cx("du-foundation-meter", `du-foundation-meter-${size}`, `du-foundation-status-${tone}`, className)} data-unknown={!known || undefined} data-past={past || undefined} data-over={known && share > 1 || undefined}>
      {part > 0 && <i style={{ inlineSize: `${part * 100}%` }} />}
      {mark && <b style={{ insetInlineStart: `${Math.min(1, Math.max(0, mark.at)) * 100}%` }} title={mark.label} />}
    </span>
  );
}

/** 用到这几成时换颜色。来源已经给出结论的，以来源为准，不要再用它。 */
export function toneOfShare(share: number | undefined, [warning, danger]: readonly [warning: number, danger: number], calm: Tone = "accent"): Tone {
  return share === undefined ? "neutral" : share >= danger ? "danger" : share >= warning ? "warning" : calm;
}
