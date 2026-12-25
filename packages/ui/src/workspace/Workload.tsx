import { Empty } from "../foundation/empty.tsx";
import { Icon } from "../foundation/icon.tsx";
import type { Person } from "./types.ts";
import { PersonLine } from "./People.tsx";
import { useControlled } from "./internal/hooks.ts";
import "./styles/base.css";
import { SkeletonRows } from "../foundation/loading.tsx";
import "./styles/people.css";

export interface WorkloadEntry {
  person: Person;
  active: number;
  /** 已指派、还没开始的数量。 */
  waiting?: number;
  /** 可以同时承担的数量；不给则按这一组里最忙的人来画。 */
  capacity?: number;
  note?: string;
}

export interface WorkloadProps {
  entries: readonly WorkloadEntry[];
  title?: string;
  unit?: string;
  /** 选中的人，常用来筛选旁边的看板。 */
  selected?: readonly string[];
  defaultSelected?: readonly string[];
  onSelectedChange?: (ids: string[]) => void;
  selectable?: boolean;
  sort?: "given" | "busiest";
  loading?: boolean;
}

const NONE: readonly string[] = [];

/** 每个人手上有多少。满了、超了都写成文字，条形只是辅助。 */
export function Workload({
  entries, title = "手头工作", unit = "项", selected, defaultSelected = NONE, onSelectedChange, selectable = false, sort = "given", loading = false,
}: WorkloadProps) {
  const [chosen, setChosen] = useControlled<readonly string[]>(selected, defaultSelected, (next) => onSelectedChange?.([...next]));
  const total = (entry: WorkloadEntry) => entry.active + (entry.waiting ?? 0);
  const peak = Math.max(1, ...entries.map((entry) => Math.max(total(entry), entry.capacity ?? 0)));
  const rows = sort === "busiest"
    ? [...entries].sort((a, b) => total(b) / (b.capacity ?? peak) - total(a) / (a.capacity ?? peak))
    : entries;

  return (
    <section className="du-workspace-root du-workspace-workload" aria-label={title}>
      <header className="du-workspace-head"><h3>{title}</h3></header>
      {loading ? <SkeletonRows rows={3} label="正在载入工作量" /> : rows.length === 0 ? <Empty art={<Icon name="person" size="lg" />} title="还没有人承担工作" /> : (
        <ul className="du-workspace-list">
          {rows.map((entry) => {
            const { person, active, waiting = 0, capacity } = entry;
            const sum = active + waiting;
            const scale = capacity === undefined ? peak : Math.max(capacity, sum, 1);
            const state = capacity === undefined ? "open" : sum > capacity ? "over" : sum === capacity ? "full" : "open";
            const words = [
              `${active} ${unit}进行中`,
              waiting > 0 && `${waiting} ${unit}待开始`,
              state === "over" && capacity !== undefined && `超出 ${sum - capacity} ${unit}`,
              state === "full" && "已满",
            ].filter(Boolean).join("，");
            const body = (
              <>
                <PersonLine person={person} size="sm" note={entry.note} />
                <span className="du-workspace-load">
                  <span className="du-workspace-load-track" aria-hidden="true">
                    <span data-part="active" style={{ inlineSize: `${(active / scale) * 100}%` }} />
                    <span data-part="waiting" style={{ inlineSize: `${(waiting / scale) * 100}%` }} />
                    {state === "over" && capacity !== undefined && <i style={{ insetInlineStart: `${(capacity / scale) * 100}%` }} />}
                  </span>
                  <span className="du-workspace-load-text">{sum === 0 ? "空闲" : words}</span>
                </span>
              </>
            );
            const on = chosen.includes(person.id);
            return (
              <li key={person.id} data-state={state}>
                {selectable ? (
                  <button
                    type="button"
                    className="du-workspace-load-row"
                    aria-pressed={on}
                    onClick={() => setChosen(on ? chosen.filter((id) => id !== person.id) : [...chosen, person.id])}
                  >
                    {body}
                  </button>
                ) : <div className="du-workspace-load-row">{body}</div>}
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}
