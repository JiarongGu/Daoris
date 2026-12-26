import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Badge } from "../../foundation/status.tsx";
import { Icon } from "../../foundation/icon.tsx";
import type { KindPlace, KindRoute } from "./model.ts";
import { layerTitle, stanceIcon } from "./Standing.tsx";
import type { ServiceStance, ServiceTarget } from "./types.ts";
import { useServiceWords } from "./words.tsx";
import "./services.css";

const order: readonly ServiceStance[] = ["intercepts", "takes", "follows"];

export interface KindRoutesProps extends RootProps<HTMLUListElement> {
  /** 用 kindRoutes 从读数里取。 */
  routes: readonly KindRoute[];
  /** 正在看的那一种。 */
  current?: string;
  onLocate?: (target: ServiceTarget) => void;
}

/** 一种消息会经过谁：先是拦截的，然后是接收的和旁听的。每一个都能点到它所在的服务。 */
export function KindRoutes({ routes, current, onLocate, className, style, ref }: KindRoutesProps) {
  const words = useServiceWords();
  const places = (list: readonly KindPlace[]) => <span className="du-preferences-route-places">{list.map(({ target, layer, stand }) => {
    const text = <>{target.plugin}<small>{layerTitle(words, layer)}{!!stand?.inHand && ` · ${words.holding(stand.inHand)}`}{!!stand?.waiting && ` · ${words.held(stand.waiting)}`}</small></>;
    const key = JSON.stringify(target);
    return onLocate ? <button key={key} type="button" onClick={() => onLocate(target)}>{text}</button> : <span key={key}>{text}</span>;
  })}</span>;
  return <ul style={style} ref={ref} className={cx("du-preferences-routes", className)} aria-label={words.byKind}>
    {routes.map((route) => <li key={route.kind} data-kind={route.kind} data-current={route.kind === current || undefined} tabIndex={-1}>
      <header><code className="du-preferences-kind">{route.kind}</code>{route.wild && <Badge size="sm" variant="outline">{words.wild}</Badge>}</header>
      <dl>{order.map((does) => <div key={does} data-empty={!route[does].length || undefined}>
        <dt title={words.stanceAbout[does]}><Icon name={stanceIcon[does]} size="sm" />{words.stances[does]}</dt>
        <dd>{route[does].length ? places(route[does]) : words.nobody[does]}
          {does === "intercepts" && route[does].length > 1 && <small>{words.orderUnknown}</small>}</dd>
      </div>)}
        {route.declared.length > 0 && <div data-tone="warning"><dt><Icon name="warning" size="sm" /></dt><dd><small>{words.declared}</small>{places(route.declared)}</dd></div>}
      </dl>
    </li>)}
  </ul>;
}
