import type { RootProps } from "../../foundation/utils.ts";
import { Button, cx, InlineMessage, Spinner, Switch, Timestamp, useActing } from "../base.ts";
import type { AppLink, Handled } from "../types.ts";
import { AppMark } from "../window/AppMark.tsx";
import { useCompanionWords } from "../words.tsx";
import "./gather.css";

export interface AppLinksProps extends Pick<RootProps, "className" | "style"> {
  links: readonly AppLink[];
  onPausedChange?: (link: AppLink, paused: boolean) => Handled;
  /** 只改能不能写回，不影响继续读。 */
  onWritableChange?: (link: AppLink, writable: boolean) => Promise<unknown> | void;
  onRetry?: (link: AppLink) => Handled;
  onDetach?: (link: AppLink) => Handled;
}

/** 一直连着的应用：看得到什么、能不能写回去、随时可以断开。读和写是两件事，分开给。 */
export function AppLinks({ links, onPausedChange, onWritableChange, onRetry, onDetach, className, style }: AppLinksProps) {
  const words = useCompanionWords();
  const acting = useActing(words.failed);
  if (links.length === 0) return <p style={style} className="du-companion-links-none">{words.links.none}</p>;
  return (
    <ul style={style} aria-label={words.links.list} className={cx("du-companion-links", className)}>
      {links.map((link) => {
        const { app, state, scope, readAt, writable, error } = link;
        const run = (act: string, work: () => Handled) => { void acting.run(`${app.id}:${act}`, work); };
        const going = state === "live" || state === "paused";
        return (
          <li key={app.id} data-state={state}>
            <div className="du-companion-links-head">
              <AppMark app={app} size="md" />
              <div className="du-companion-links-words">
                <b>{app.title ?? app.name}</b>
                <span>
                  {state === "connecting" ? <Spinner size="xs" /> : <i aria-hidden="true" />}{words.links.states[state]}{scope && ` · ${scope}`}
                  {readAt !== undefined && going && <> · {words.links.readAt} <Timestamp at={readAt} /></>}
                </span>
              </div>
              <div className="du-companion-links-acts">
                {going && onPausedChange && <Button size="xs" variant="ghost" busy={acting.busy === `${app.id}:pause`} onClick={() => run("pause", () => onPausedChange(link, state === "live"))}>{state === "live" ? words.links.pause : words.links.resume}</Button>}
                {(state === "failed" || state === "ended") && onRetry && <Button size="xs" variant="ghost" busy={acting.busy === `${app.id}:retry`} onClick={() => run("retry", () => onRetry(link))}>{words.retry}</Button>}
                {onDetach && state !== "ended" && <Button size="xs" variant="ghost" busy={acting.busy === `${app.id}:detach`} aria-label={`${words.links.detach} ${app.name}`} onClick={() => run("detach", () => onDetach(link))}>{words.links.detach}</Button>}
              </div>
            </div>
            {error && <InlineMessage tone="danger">{error}</InlineMessage>}
            {writable !== undefined && onWritableChange && state !== "ended" && (
              <Switch size="sm" side checked={writable} onChange={(next) => onWritableChange(link, next)} label={words.links.write} description={words.links.writeDetail} />
            )}
          </li>
        );
      })}
      {acting.error && <li><InlineMessage tone="danger">{acting.error}</InlineMessage></li>}
    </ul>
  );
}

export interface SharingBarProps extends RootProps {
  links: readonly AppLink[];
  /** 全部断开，一步到位。 */
  onStop: () => Handled;
  /** 按一下看详细，例如打开 AppLinks。 */
  onOpen?: () => void;
}

/** 小窗顶上的一条：现在正看着哪些应用。没有正在看的就不出现。 */
export function SharingBar({ links, onStop, onOpen, className, style, ref }: SharingBarProps) {
  const words = useCompanionWords();
  const acting = useActing(words.failed);
  const live = links.filter((link) => link.state === "live");
  if (live.length === 0) return null;
  const said = live.length === 1 ? words.window.about(live[0]!.app.title ?? live[0]!.app.name) : words.links.sharing(live.length);
  const body = <><span className="du-companion-sharing-marks">{live.slice(0, 3).map(({ app }) => <AppMark key={app.id} app={app} size="xs" />)}</span><span>{said}</span></>;
  return (
    <div style={style} ref={ref} role="status" className={cx("du-companion-sharing", className)}>
      {onOpen ? <button type="button" className="du-companion-sharing-say" onClick={onOpen}>{body}</button> : <span className="du-companion-sharing-say">{body}</span>}
      {acting.error && <InlineMessage tone="danger">{acting.error}</InlineMessage>}
      <Button size="xs" variant="ghost" busy={acting.busy === "stop"} onClick={() => { void acting.run("stop", onStop); }}>{live.length > 1 ? words.links.stopAll : words.links.detach}</Button>
    </div>
  );
}
