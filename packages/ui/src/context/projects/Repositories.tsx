import { useWords } from "../../foundation/words.tsx";
import { useLayoutEffect, useMemo, useRef, useState } from "react";
import { Empty } from "../../foundation/Empty.tsx";
import { Badge } from "../../foundation/Status.tsx";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { cx, type Tone, type RootProps } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import type { Awaitable } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { Meta, Section } from "../parts/Basics.tsx";
import { layerRepositories, reach, route } from "./graph.ts";
import type { Repository } from "./types.ts";
import "../parts/parts.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { ConfirmDialog } from "../../navigation/overlay/Dialog.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import "./projects.css";

const stateTone: Record<NonNullable<Repository["state"]>, Tone> = { clean: "neutral", changed: "warning", ahead: "info", behind: "warning", missing: "danger", syncing: "info" };

export interface RepositoryMapProps extends RootProps {
  repositories: readonly Repository[];
  onAdd?: () => void;
  onOpen?: (repository: Repository) => void;
  /** 改这个仓库依赖谁。会形成循环的选项已经挡住。 */
  onUsesChange?: (repository: Repository, uses: string[]) => Awaitable;
  onIncludedChange?: (repository: Repository, included: boolean) => Awaitable;
  onRemove?: (repository: Repository) => Awaitable;
}

/** 一个项目的几个仓库和它们的依赖。指着一个，就看到它依赖谁、改了会影响谁。 */
export function RepositoryMap({ repositories, onAdd, onOpen, onUsesChange, onIncludedChange, onRemove, className,  }: RepositoryMapProps) {
  const { list: listed } = useWords();
  const { repositories: w, common } = useContextWords();
  const [focus, setFocus] = useState<string>();
  const [removing, setRemoving] = useState<Repository>();
  const task = useTask();
  const board = useRef<HTMLDivElement>(null);
  const [lines, setLines] = useState<{ from: string; to: string; d: string }[]>([]);
  const { levels, cycle } = useMemo(() => layerRepositories(repositories), [repositories]);
  const name = (each: string) => repositories.find((repository) => repository.id === each)?.name ?? each;
  const names = (ids: readonly string[]) => listed(ids.map(name));
  const related = useMemo(() => {
    if (!focus) return undefined;
    return new Set([focus, ...reach(repositories, focus, "up"), ...reach(repositories, focus, "down")]);
  }, [repositories, focus]);

  useLayoutEffect(() => {
    const node = board.current;
    if (!node) return;
    const draw = () => {
      const base = node.getBoundingClientRect();
      const boxes = new Map([...node.querySelectorAll<HTMLElement>("[data-repository]")].map((each) => [each.dataset.repository!, each.getBoundingClientRect()]));
      setLines(repositories.flatMap((each) => (each.uses ?? []).flatMap((use) => {
        const from = boxes.get(use);
        const to = boxes.get(each.id);
        // 窄的时候各层上下叠放，线会穿过卡片，改用文字说明
        if (!from || !to || to.left < from.right) return [];
        const x1 = from.right - base.left + node.scrollLeft;
        const y1 = from.top + from.height / 2 - base.top;
        const x2 = to.left - base.left + node.scrollLeft;
        const y2 = to.top + to.height / 2 - base.top;
        const between = [...boxes.values()].filter((box) => box.left > from.right && box.right < to.left);
        return [{ from: use, to: each.id, d: route(x1, y1, x2, y2, between.map((box) => ({ left: box.left - base.left + node.scrollLeft, right: box.right - base.left + node.scrollLeft, top: box.top - base.top, bottom: box.bottom - base.top }))) }];
      })));
    };
    draw();
    const watch = new ResizeObserver(draw);
    watch.observe(node);
    return () => watch.disconnect();
  }, [repositories]);

  return (
    <Section className={className} title={w.title} description={w.hint} actions={onAdd && <Button size="sm" icon="plus" onClick={onAdd}>{w.add}</Button>}>
      {cycle.length > 0 && <Callout size="sm" tone="warning">{w.cycle(names(cycle))}</Callout>}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {repositories.length === 0 ? <Empty art={<Icon name="branch" size="xl" />} title={w.empty} description={w.emptyHint} actions={onAdd && <Button size="sm" icon="plus" onClick={onAdd}>{w.add}</Button>} /> : (
        <div ref={board} className="du-context-repos" onPointerLeave={() => setFocus(undefined)}>
          <svg aria-hidden="true" className="du-context-repo-lines">
            {lines.map((line) => <path key={`${line.from}>${line.to}`} d={line.d} data-lit={(related?.has(line.from) && related.has(line.to)) || undefined} data-dim={(related && !(related.has(line.from) && related.has(line.to))) || undefined} />)}
          </svg>
          {levels.map((level, at) => (
            <ul key={at} aria-label={w.level(at + 1)}>
              {level.map((each) => {
                const users = repositories.filter((other) => other.uses?.includes(each.id)).map((other) => other.id);
                const blocked = reach(repositories, each.id, "down");
                const impact = blocked.size;
                return (
                  <li key={each.id} data-repository={each.id} className={cx("du-context-repo", "du-context-hit")} data-dim={(related && !related.has(each.id)) || undefined} data-off={each.included === false || undefined}
                    onPointerEnter={() => setFocus(each.id)} onFocus={() => setFocus(each.id)} onBlur={() => setFocus(undefined)}>
                    <div className="du-context-row">
                      <Icon name="branch" size="md" className="du-context-faint" />
                      {onOpen ? <button type="button" className="du-context-cover du-context-strong du-context-clip du-context-grow" onClick={() => onOpen(each)}>{each.name}</button> : <span className="du-context-strong du-context-clip du-context-grow">{each.name}</span>}
                      <div className="du-context-over du-context-row">
                        {onIncludedChange && <IconButton size="xs" icon={each.included === false ? "eyeOff" : "eye"} label={`${each.name}，${each.included === false ? w.excluded : w.included}`} hint={each.included === false ? w.excluded : w.included} pressed={each.included !== false} action={() => task.run(() => onIncludedChange(each, each.included === false))} />}
                        <MenuButton size="xs" label={`${each.name}，${common.more}`} entries={[
                          onUsesChange && repositories.length > 1 && { type: "label", label: w.usesHeading },
                          ...(onUsesChange ? repositories.filter((other) => other.id !== each.id).map((other) => {
                            const on = each.uses?.includes(other.id) ?? false;
                            return { id: other.id, label: other.name, checked: on, keepOpen: true, disabledReason: !on && blocked.has(other.id) ? w.cycleBlocked : undefined, onSelect: () => void task.run(() => onUsesChange(each, on ? each.uses!.filter((use) => use !== other.id) : [...(each.uses ?? []), other.id])) };
                          }) : []),
                          onRemove && { type: "separator" },
                          onRemove && { id: "remove", label: w.remove, icon: "close", danger: true, onSelect: () => setRemoving(each) },
                        ]} />
                      </div>
                    </div>
                    {each.description && <p className="du-context-note">{each.description}</p>}
                    <Meta>
                      {each.branch && <span className="du-context-mono">{each.branch}</span>}
                      {each.state && each.state !== "clean" && <Badge tone={stateTone[each.state]}>{w.states[each.state]}</Badge>}
                      {impact > 0 && <span>{w.impact(impact)}</span>}
                    </Meta>
                    <p className="du-context-repo-words">{each.uses?.length ? w.uses(names(each.uses)) : w.independent}{users.length > 0 && `；${w.usedBy(names(users))}`}</p>
                  </li>
                );
              })}
            </ul>
          ))}
        </div>
      )}
      {removing && <ConfirmDialog open title={w.removeAsk(removing.name)} confirmLabel={w.remove} tone="danger" onOpenChange={() => setRemoving(undefined)} onConfirm={() => onRemove?.(removing)}>{w.removeNote}</ConfirmDialog>}
    </Section>
  );
}
