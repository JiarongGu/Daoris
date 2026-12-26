import type { RootProps } from "../../foundation/utils.ts";
import type { ReactNode } from "react";
import { useAct } from "../core/act.ts";
import { ControlList, type Control, type ControlValue, type ControlValues } from "../core/controls.tsx";
import { Button, cx } from "../core/foundation.ts";
import { useArtifactWords } from "../words.tsx";
import "./tweaks.css";

export interface TweakPanelProps extends RootProps {
  controls: readonly Control[];
  values: ControlValues;
  /** 这一版本来的值。 */
  initial: ControlValues;
  /** 每动一下都报告，预览跟着变，不必重新生成。 */
  onChange: (values: ControlValues) => void;
  /** 把现在的样子存成新版本。 */
  onSave?: ((values: ControlValues) => unknown) | undefined;
  /** 请助手再给几个可以调的量。 */
  onAskMore?: (() => unknown) | undefined;
  description?: ReactNode;
}

export const tweakChanges = (initial: ControlValues, values: ControlValues): string[] =>
  Object.keys(values).filter((id) => initial[id] !== undefined && initial[id] !== values[id]);

/** 微调：颜色、间距、字号这类小改动直接拖，不用每次都写一句话等一轮。 */
export function TweakPanel({ controls, values, initial, onChange, onSave, onAskMore, description, className, style, ref }: TweakPanelProps) {
  const t = useArtifactWords();
  const save = useAct(onSave);
  const ask = useAct(onAskMore);
  const changed = tweakChanges(initial, values).length;
  const set = (id: string, value: ControlValue) => { save.clear(); onChange({ ...values, [id]: value }); };
  return (
    <div style={style} ref={ref} className={cx("du-artifacts-tweaks", className)}>
      {description && <p className="du-artifacts-tweaks-note">{description}</p>}
      <ControlList controls={controls} values={values} initial={initial} onChange={set} disabled={save.busy} />
      {onAskMore && <Button size="sm" variant="ghost" icon="plus" busy={ask.busy} onClick={() => void ask.run()}>{ask.error ?? t.tweak.askMore}</Button>}
      {changed > 0 && (
        <footer>
          <span role={save.error ? "alert" : "status"} data-problem={Boolean(save.error) || undefined}>{save.error ?? t.tweak.changed(changed)}</span>
          <Button size="sm" variant="ghost" disabled={save.busy} onClick={() => onChange({ ...values, ...initial })}>{t.tweak.reset}</Button>
          {onSave && <Button size="sm" variant="solid" busy={save.busy} onClick={() => void save.run(values)}>{t.tweak.save}</Button>}
        </footer>
      )}
    </div>
  );
}
