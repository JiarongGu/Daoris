import { createContext, use, useMemo, type MouseEvent, type ReactNode } from "react";
import { Button, ButtonLink, type ButtonLook } from "../foundation/button.tsx";
import { useLatest } from "../foundation/hooks.ts";
import type { IconSource } from "../foundation/icon.tsx";
import { Link } from "../foundation/text.tsx";
import { commandKey, cx } from "../foundation/utils.ts";
import { findRenderer } from "./core.ts";
import type { Display, DisplayActionEvent, DisplayProblem, DisplayRendererEntry, DisplayRenderers, DisplaySpot, DisplayVisit } from "./types.ts";
import { displayChinese, type DisplayWords } from "./words.tsx";
import "./displays.css";

/** 一个地址通向哪里。href 有值就能用中键、右键打开。 */
export interface DisplayPlace {
  outside: boolean;
  href?: string;
}

/** 默认的认法：http 和 https 是网址；写着其他协议的不去；剩下的是界面里的地方。 */
export function displayPlace(to: string): DisplayPlace | undefined {
  // 浏览器读地址时会丢掉开头的控制字符和夹在中间的换行、制表符，这里先照做，免得藏着的协议混过去。
  const address = to.replace(/^[\u0000-\u0020]+|[\t\r\n]/gu, "").trim();
  if (/^https?:\/\//iu.test(address)) return { outside: true, href: address };
  return !address || /^(?:[a-z][a-z\d+.-]*:|[\\/]{2})/iu.test(address) ? undefined : { outside: false };
}

type Went = (visit: DisplayVisit) => boolean | void;

interface Host {
  find: (kind: string) => DisplayRendererEntry;
  placeOf: (to: string) => DisplayPlace | undefined;
  went: Went | undefined;
  /** 去那里。没人接时由浏览器打开，native 表示被点的元素自己会打开。返回有没有人接。 */
  visit: (visit: Omit<DisplayVisit, "outside">, native?: boolean) => boolean;
  leads: (to: string | undefined) => to is string;
  act: ((event: DisplayActionEvent) => unknown) | undefined;
  tell: (problem: DisplayProblem) => void;
  again: ((problem: DisplayProblem) => unknown) | undefined;
  words: DisplayWords;
}

function roads(placeOf: Host["placeOf"], went: Went | undefined): Pick<Host, "placeOf" | "went" | "visit" | "leads"> {
  return {
    placeOf, went,
    // 界面里的地方要么有人接，要么自己有地址；两样都没有就是去不了。
    leads: (to): to is string => {
      const at = to === undefined ? undefined : placeOf(to);
      return at !== undefined && (went !== undefined || at.href !== undefined);
    },
    visit: (visit, native) => {
      const at = placeOf(visit.to);
      if (!at) return false;
      const said = went?.({ ...visit, outside: at.outside });
      if (went && (said === true || !at.outside)) return true;
      if (!native && at.href !== undefined) {
        if (at.outside || visit.newWindow) window.open(at.href, "_blank", "noopener,noreferrer");
        else window.location.assign(at.href);
      }
      return false;
    },
  };
}

const alone: Host = {
  find: () => undefined, ...roads(displayPlace, undefined),
  act: undefined, tell: () => undefined, again: undefined, words: displayChinese,
};

const HostContext = createContext<Host>(alone);
export const useHost = (): Host => use(HostContext);

/** 显示一更新就换的部分单独放，没变的块不会跟着重画。 */
interface Given { displays: readonly Display[]; place: string | undefined }
const GivenContext = createContext<Given>({ displays: [], place: undefined });
export const useGiven = (): Given => use(GivenContext);

/** 正在画的是哪个显示的哪一块。块里再放块时，不用一层层往下传。 */
export const SpotContext = createContext<DisplaySpot>({ path: [] });
export const useSpot = (): DisplaySpot => use(SpotContext);

export interface DisplayProviderProps {
  /** 种类到画法。里层没有的，继续用外层的。 */
  renderers?: DisplayRenderers;
  /** 所有来源此刻给出的显示。交给 DisplaySlot 按位置取。 */
  displays?: readonly Display[];
  /** 现在在哪个地方，例如打开着的会话。 */
  place?: string;
  /** 去一个地方。界面里的地方要由它来走；网址返回 true 表示已经自己打开，否则交给浏览器。 */
  onVisit?: (visit: DisplayVisit) => boolean | void;
  /** 对一个显示做一件事。返回 Promise 时按钮显示进行中，失败的原因写在那个面板里。 */
  onAction?: (event: DisplayActionEvent) => unknown;
  /** 有一块没有画法、读不懂或者画出错。同一个问题只说一次。 */
  onProblem?: (problem: DisplayProblem) => void;
  /** 在出错的地方按了“重试”。可以借机重新取一份画法，返回的 Promise 完成后再画。 */
  onRetry?: (problem: DisplayProblem) => unknown;
  /** 换掉认地址的办法。返回 undefined 的只显示文字，不能点。 */
  places?: (to: string) => DisplayPlace | undefined;
  words?: Partial<DisplayWords>;
  children?: ReactNode;
}

/** 告诉里面的面板和分块：用什么画、事情交给谁。可以一层套一层，里层只写不同的部分。 */
export function DisplayProvider({ renderers, displays, place, onVisit, onAction, onProblem, onRetry, places, words, children }: DisplayProviderProps) {
  const outer = use(HostContext);
  const visited = useLatest(onVisit);
  const acted = useLatest(onAction);
  const told = useLatest(onProblem);
  const retried = useLatest(onRetry);
  const [canVisit, canAct, canTell, canRetry] = [Boolean(onVisit), Boolean(onAction), Boolean(onProblem), Boolean(onRetry)];
  const placeOf = places ?? outer.placeOf;
  const went = canVisit ? visited : outer.went;
  const road = useMemo(() => roads(placeOf, went), [placeOf, went]);
  const host = useMemo<Host>(() => ({
    ...road,
    find: renderers ? (kind) => findRenderer(renderers, kind) ?? outer.find(kind) : outer.find,
    act: canAct ? acted : outer.act,
    tell: canTell ? told : outer.tell,
    again: canRetry ? retried : outer.again,
    words: words ? { ...outer.words, ...words } : outer.words,
  }), [outer, road, renderers, words, canAct, canTell, canRetry, acted, told, retried]);
  const known = use(GivenContext);
  const [all, at] = [displays ?? known.displays, place ?? known.place];
  const given = useMemo<Given>(() => ({ displays: all, place: at }), [all, at]);
  return <HostContext value={host}><GivenContext value={given}>{children}</GivenContext></HostContext>;
}

export interface DisplayLinkProps extends ButtonLook {
  to: string;
  children: ReactNode;
  /** 画成按钮；默认是句子里的链接。 */
  button?: boolean;
  icon?: IconSource;
  className?: string;
}

/** 通向一个地方的链接。去不了的地方只剩文字，不会有按了没反应的链接。 */
export function DisplayLink({ to, children, button, icon, variant, tone, size = "sm", className }: DisplayLinkProps) {
  const host = useHost();
  const spot = useSpot();
  if (!host.leads(to)) return <span className={className}>{children}</span>;
  const { outside, href } = host.placeOf(to) ?? { outside: false };
  const go = (event: MouseEvent) => {
    if (host.visit({ ...spot, to, newWindow: commandKey(event) }, href !== undefined)) event.preventDefault();
  };
  const look = { variant, tone, size };
  if (href !== undefined) {
    return button
      ? <ButtonLink {...look} href={href} external={outside} icon={icon} className={className} onClick={go}>{children}</ButtonLink>
      : <Link href={href} external={outside} className={className} onClick={go}>{children}</Link>;
  }
  return button
    ? <Button {...look} icon={icon} className={className} onClick={go}>{children}</Button>
    : <button type="button" className={cx("du-foundation-link", "du-displays-link", className)} onClick={go}>{children}</button>;
}
