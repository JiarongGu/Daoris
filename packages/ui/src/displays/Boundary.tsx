import { Component, type ReactNode } from "react";
import { Button } from "../foundation/Button.tsx";
import { Callout, InlineMessage } from "../foundation/Feedback.tsx";
import { useWords } from "../foundation/words.tsx";
import { useHost, useSpot } from "./Host.tsx";
import type { DisplayBlock } from "./types.ts";
import "./displays.css";

interface GuardProps {
  /** 其中任何一个换了，就当作换了内容，再试一次。 */
  resetOn: readonly unknown[];
  onError?: (error: unknown) => void;
  fallback: (error: unknown, retry: () => void) => ReactNode;
  children: ReactNode;
}

interface GuardState {
  failed: boolean;
  error?: unknown;
  resetOn: readonly unknown[];
}

const changed = (before: readonly unknown[], after: readonly unknown[]) =>
  before.length !== after.length || before.some((value, at) => !Object.is(value, after[at]));

const said = (error: unknown): string => error instanceof Error ? `${error.name}: ${error.message}` : String(error);

/* 只有类组件接得住渲染时的错误。 */
class Guard extends Component<GuardProps, GuardState> {
  state: GuardState = { failed: false, resetOn: this.props.resetOn };
  told: string | undefined;

  static getDerivedStateFromError(error: unknown): Partial<GuardState> { return { failed: true, error }; }

  static getDerivedStateFromProps(props: GuardProps, state: GuardState): Partial<GuardState> | null {
    return changed(state.resetOn, props.resetOn) ? { failed: false, error: undefined, resetOn: props.resetOn } : null;
  }

  componentDidCatch(error: unknown) {
    // 每秒更新、每次都错在同一处的，只说一次。
    const text = said(error);
    if (this.told === text) return;
    this.told = text;
    this.props.onError?.(error);
  }

  componentDidUpdate() { if (!this.state.failed) this.told = undefined; }

  retry = () => this.setState({ failed: false, error: undefined });

  render() { return this.state.failed ? this.props.fallback(this.state.error, this.retry) : this.props.children; }
}

export interface DisplayBoundaryProps {
  /** 没能显示的是什么，写在提示里。 */
  title?: string;
  /** 内容换了就给个新值，会自动再试一次。 */
  resetOn?: readonly unknown[];
  /** 哪一块出的错，交给 onProblem 和 onRetry。 */
  block?: DisplayBlock;
  /** 画在一行字里。 */
  inline?: boolean;
  /** 出错时仍能给人看的内容，例如这块的文字。 */
  instead?: ReactNode;
  children: ReactNode;
}

const fresh: readonly unknown[] = [];

/** 里面画出错时，只换掉这一处，并给出重试。分块和面板已经自带，用在自己画的内容外面。 */
export function DisplayBoundary({ title, resetOn = fresh, block, inline, instead, children }: DisplayBoundaryProps) {
  const { tell, again: retried, words } = useHost();
  const spot = useSpot();
  const common = useWords();
  const problem = (error: unknown) => ({ ...spot, reason: "threw" as const, error, ...(block ? { block } : {}) });
  const name = title ?? words.threw;
  return (
    <Guard resetOn={resetOn} onError={(error) => tell(problem(error))} fallback={(error, retry) => {
      if (inline) return <InlineMessage tone="danger" live={false} title={said(error)}>{name}</InlineMessage>;
      const again = async () => {
        // 重新取画法也没成的话，再画一次仍会停在这里，原因就在下面。
        try { await retried?.(problem(error)); } catch { /* 见上 */ }
        retry();
      };
      return (
        <div className="du-displays-fallback">
          <Callout tone="danger" role="status" title={name} details={<pre className="du-displays-reason">{said(error)}</pre>}
            actions={<Button size="sm" icon="refresh" action={again}>{common.retry}</Button>}>{words.unharmed}</Callout>
          {instead}
        </div>
      );
    }}>{children}</Guard>
  );
}
