import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useWorkspaceWords } from "./words.ts";
import { Badge } from "../foundation/Status.tsx";
import { LoadBar } from "../operations/crew/Line.tsx";
import { Empty } from "../foundation/Empty.tsx";
import { Icon } from "../foundation/Icon.tsx";
import type { Person } from "./types.ts";
import { PersonLine } from "./People.tsx";
import { useControlled } from "./internal/hooks.ts";
import "./styles/base.css";
import { SkeletonRows } from "../foundation/Loading.tsx";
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

export interface WorkloadProps extends RootProps<HTMLElement> {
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
  entries, title: ownTitle, unit: ownUnit, selected, defaultSelected = NONE, onSelectedChange, selectable = false, sort = "given", loading = false, className, style, ref,
}: WorkloadProps) {
  const w = useWorkspaceWords();
  const title = ownTitle ?? w.workInHand;
  const unit = ownUnit ?? w.unit;
  const [chosen, setChosen] = useControlled<readonly string[]>(selected, defaultSelected, (next) => onSelectedChange?.([...next]));
  const total = (entry: WorkloadEntry) => entry.active + (entry.waiting ?? 0);
  const share = (entry: WorkloadEntry) => total(entry) / (entry.capacity ?? Math.max(1, ...entries.map(total)));
  const rows = sort === "busiest"
    ? [...entries].sort((a, b) => share(b) - share(a))
    : entries;

  return (
    <section style={style} ref={ref} className={cx("du-workspace-root du-workspace-workload", className)} aria-label={title}>
      <header className="du-workspace-head"><h3>{title}</h3></header>
      {loading ? <SkeletonRows rows={3} label={w.loadingLoad} /> : rows.length === 0 ? <Empty art={<Icon name="person" size="lg" />} title={w.noWork} /> : (
        <ul className="du-workspace-list">
          {rows.map((entry) => {
            const { person, active, waiting = 0, capacity } = entry;
            const sum = active + waiting;
            const body = (
              <>
                <PersonLine person={person} size="sm" description={entry.note} />
                <span className="du-workspace-load">
                  {sum === 0 ? <span className="du-workspace-hint">{w.free}</span> : <LoadBar load={{ busy: active, waiting }} />}
                  {capacity !== undefined && sum > capacity && <Badge size="sm" tone="danger">{w.over}{" "} {sum - capacity} {unit}</Badge>}
                  {capacity !== undefined && sum === capacity && <Badge size="sm">{w.full}</Badge>}
                </span>
              </>
            );
            const on = chosen.includes(person.id);
            return (
              <li key={person.id}>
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
