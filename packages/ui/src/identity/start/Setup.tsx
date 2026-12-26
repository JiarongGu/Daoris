// 第一次打开。先让人看见能做什么，要的东西一样一样来，随时能先跳过，回来时还在原处。
import type { RootProps } from "../../foundation/utils.ts";
import { useId, type ReactNode } from "react";
import type { IconSource } from "../core/types.ts";
import { useAccessWords } from "../Settings.tsx";
import { useReport } from "../parts/act.ts";
import { Trouble } from "../parts/Bits.tsx";
import { usePhase } from "../parts/phase.ts";
import { Button, Card, Disclosure, Icon, IconButton, ProgressRing, Steps, cx } from "../parts/shared.ts";
import "../styles/base.css";
import "../styles/start.css";

export interface StartChoice {
  id: string;
  title: string;
  description?: string;
  icon?: IconSource;
  unavailable?: string;
}

export interface StartPageProps extends RootProps<HTMLElement> {
  title: ReactNode;
  description?: ReactNode;
  art?: ReactNode;
  /** 几条不同的开头：连一个账号、从另一台设备搬来、先看看。第一条是推荐的。 */
  choices: readonly StartChoice[];
  onSelect: (choice: string) => unknown;
  footer?: ReactNode;
}

/** 欢迎页。 */
export function StartPage({ title, description, art, choices, onSelect, footer, className, style, ref }: StartPageProps) {
  const report = useReport({ onSelect });
  return (
    <section style={style} ref={ref} className={cx("du-identity du-identity-welcome", className)}>
      {art}
      <h2>{title}</h2>
      {description && <p>{description}</p>}
      <div className="du-identity-welcome-choices" aria-busy={choices.some((one) => report.busy(one.id)) || undefined}>
        {choices.map((one) => <Card key={one.id} icon={one.icon} title={one.title} description={one.unavailable ?? one.description} disabled={!!one.unavailable} onPress={() => report.send("onSelect", [one.id], one.id)} footer={report.error(one.id) && <Trouble of={report} at={one.id} />} />)}
      </div>
      {footer && <footer>{footer}</footer>}
    </section>
  );
}

export interface SetupStep {
  id: string;
  title: string;
  description?: ReactNode;
  content: ReactNode;
  /** 可以先跳过。 */
  optional?: boolean;
  /** 还不能往下走的原因。 */
  blocked?: string;
  /** 换掉“下一步”。 */
  nextLabel?: string;
  /** 自己有主按钮的一步，例如登录，不再画“下一步”。 */
  ownNext?: boolean;
  state?: "done" | "current" | "failed" | "next";
}

export interface SetupFlowProps extends RootProps<HTMLElement> {
  steps: readonly SetupStep[];
  current: string;
  onStepChange: (step: string) => unknown;
  /** 不给就不能跳过。 */
  onSkip?: (step: string) => unknown;
  onFinish: () => unknown;
  /** 先离开，以后再接着做。不给就不出现。 */
  onLeave?: () => unknown;
  title?: string;
  finishLabel?: string;
}

/** 一步一步的向导。走到哪由宿主记着，关掉再开还在那一步。 */
export function SetupFlow({ steps, current, onStepChange, onSkip, onFinish, onLeave, title, finishLabel, className, style, ref }: SetupFlowProps) {
  const w = useAccessWords().start, report = useReport({ onStepChange, onSkip, onFinish, onLeave }), at = Math.max(0, steps.findIndex((step) => step.id === current)), step = steps[at], id = useId();
  const box = usePhase(current, step && w.stepOf(at + 1, steps.length, step.title));
  if (!step) return null;
  const last = at === steps.length - 1, go = (to: number) => report.send("onStepChange", [steps[to]!.id], "go"), busy = report.busy("go");
  const forward = (skip: boolean) => { if (skip) report.send("onSkip", [step.id], "go"); else if (last) report.send("onFinish", [], "go"); else go(at + 1); };
  return (
    <section style={style} ref={ref} className={cx("du-identity du-identity-flow", className)} aria-label={title ?? w.title}>
      <div>
        <aside><Steps label={title ?? w.title} orientation="vertical" size="sm" current={current} onSelect={(to: string) => go(steps.findIndex((one) => one.id === to))} items={steps.map((one) => ({ id: one.id, label: one.title, state: one.state, optional: one.optional ? w.optional : undefined }))} /></aside>
        <div {...box} className="du-identity-flow-page" role="group" aria-labelledby={id}>
          <header><small>{w.progress(at + 1, steps.length)}</small><h3 id={id}>{step.title}</h3>{step.description && <p>{step.description}</p>}</header>
          <div className="du-identity-flow-content">{step.content}</div>
          <Trouble of={report} at="go" />
          <footer className="du-identity-acts">
            {at > 0 && <Button variant="ghost" icon="arrowLeft" disabled={busy} onClick={() => go(at - 1)}>{w.back}</Button>}
            {onLeave && <Button variant="ghost" disabled={busy} onClick={() => report.send("onLeave", [], "go")}>{w.leave}</Button>}
            <span />
            {step.optional && onSkip && <Button variant="ghost" disabled={busy} onClick={() => forward(true)}>{w.skip}</Button>}
            {!step.ownNext && <Button variant="solid" busy={busy} disabledReason={step.blocked} onClick={() => forward(false)}>{step.nextLabel ?? (last ? finishLabel ?? w.finish : w.next)}</Button>}
          </footer>
        </div>
      </div>
    </section>
  );
}

export interface ChecklistItem {
  id: string;
  title: string;
  description?: string;
  done?: boolean;
  /** 按钮上的字。 */
  label?: string;
  optional?: boolean;
  blocked?: string;
}

export interface SetupChecklistProps extends RootProps {
  items: readonly ChecklistItem[];
  onSelect: (item: string) => unknown;
  /** 整块收走。不给就不出现。 */
  onDismiss?: () => unknown;
  title?: string;
  defaultOpen?: boolean;
}

/** 开始用了之后还差的几件事。做一件少一件，不想要可以整块收走。必做的都做完就自己写“好了”。 */
export function SetupChecklist({ items, onSelect, onDismiss, title, defaultOpen = true, className, style, ref }: SetupChecklistProps) {
  const words = useAccessWords(), w = words.start, report = useReport({ onSelect, onDismiss }), done = items.filter((item) => item.done).length, first = items.find((item) => !item.done && !item.blocked);
  const ready = items.every((item) => item.done || item.optional);
  return (
    <div style={style} ref={ref} className={cx("du-identity du-identity-todo", className)}>
      <Disclosure variant="boxed" defaultOpen={defaultOpen} title={title ?? w.todo} description={ready ? w.ready : first && w.nextUp(first.title)}
        end={<ProgressRing value={done} max={items.length} label={w.progressLabel} valueText={w.doneOf(done, items.length)} size={22} tone={done === items.length ? "success" : "accent"} />}>
        <ul className="du-identity-todo-list">
          {items.map((item) => (
            <li key={item.id} data-done={item.done || undefined}>
              <Icon name={item.done ? "success" : "circleDashed"} size="lg" label={item.done ? w.done : w.notDone} />
              <div><span>{item.title}{item.optional && !item.done && <small>{w.optional}</small>}</span>{item.description && !item.done && <small>{item.description}</small>}<Trouble of={report} at={item.id} /></div>
              {!item.done && <Button size="sm" variant={item === first ? "solid" : "outline"} busy={report.busy(item.id)} disabledReason={item.blocked} onClick={() => report.send("onSelect", [item.id], item.id)}>{item.label ?? w.go}</Button>}
            </li>
          ))}
        </ul>
      </Disclosure>
      {onDismiss && <IconButton icon="close" size="xs" label={w.dismiss} onClick={() => report.send("onDismiss", [], "dismiss")} />}
    </div>
  );
}
