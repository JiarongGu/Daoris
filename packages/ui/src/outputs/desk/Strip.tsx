// 收起之后留下的一小条，和对话顶上的入口按钮。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { Pressable } from "../../foundation/Pressable.tsx";
import { StatusDot } from "../../foundation/Status.tsx";
import { Duration } from "../../foundation/Time.tsx";
import { useLastLine } from "../core/facts.ts";
import { isLive } from "../core/gather.ts";
import { OutputMark } from "../parts/Mark.tsx";
import { useOutputs } from "../OutputsProvider.tsx";
import type { OutputItem } from "../types.ts";
import { useWords } from "../words.ts";
import "../styles/parts.css";
import "../styles/desk.css";

function Last({ item }: { item: OutputItem }) {
  const words = useWords();
  const line = useLastLine(item);
  return <small className="du-outputs-ellipsis">{isLive(item) ? line ?? words.states[item.state] : item.error ?? words.states[item.state]}</small>;
}

/** 收成一小条：还在看的那一项、用了多久、最新一行。按一下原样展开。 */
export function OutputStrip({ className, style, ref }: RootProps) {
  const words = useWords();
  const { current, latest, made, unseen, toggle, place } = useOutputs();
  // 看着的做完了，条上换成正在进行的那一项；展开后仍是原来看的。
  const item = current ?? (latest && isLive(latest) ? latest : undefined) ?? latest;
  return (
    <div style={style} ref={ref} className={cx("du-outputs-strip", className)} role="group" aria-label={words.panel}>
      <Pressable className="du-outputs-strip-open" aria-label={`${words.restore}${item ? `，${item.title}` : ""}`} onPress={toggle}>
        {item ? <><OutputMark item={item} /><span className="du-outputs-strip-words"><span className="du-outputs-ellipsis">{item.title}</span><Last item={item} /></span>
          {isLive(item) && item.startedAt !== undefined && <Duration since={item.startedAt} />}</> : <span className="du-outputs-strip-words">{words.outputsCount(made.length, unseen.size)}</span>}
      </Pressable>
      <IconButton size="xs" icon="close" label={words.close} onClick={() => place("closed")} />
    </div>
  );
}

/** 对话顶上的入口：交出了几样，有没有正在进行的，有没有做好了还没看的。 */
export function OutputButton({ size = "sm", className, style, ref }: { size?: "sm" | "md" } & RootProps<HTMLButtonElement>) {
  const words = useWords();
  const { items, made, unseen, shown, toggle } = useOutputs();
  const live = items.some((item) => isLive(item));
  const dot = unseen.size > 0 ? <StatusDot tone="accent" size="sm" /> : live ? <StatusDot tone="accent" size="sm" live /> : undefined;
  return (
    <Button style={style} ref={ref} size={size} variant="ghost" icon="layers" className={cx("du-outputs-button", className)} end={dot} aria-expanded={shown} aria-label={words.outputsCount(made.length, unseen.size)} onClick={toggle}>
      {words.outputs}{made.length > 0 && <span className="du-outputs-tally">{made.length}</span>}
    </Button>
  );
}
