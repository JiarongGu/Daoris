import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useState } from "react";
import { groupCode } from "../core/secret.ts";
import { toTime } from "../core/time.ts";
import type { Moment } from "../core/types.ts";
import { useAccessClock, useAccessWords } from "../Settings.tsx";
import { TimeLeft } from "../parts/Bits.tsx";
import { QrCode } from "../parts/QrCode.tsx";
import { Button, CopyButton, Icon, Spinner, TextField, isComposing } from "../parts/shared.ts";
import "../styles/base.css";
import "../styles/signin.css";

export interface CodeDisplayProps extends RootProps<HTMLSpanElement> {
  code: string;
  /** 过期后变灰，不再让复制。 */
  stale?: boolean;
  /** 读屏先听到这个名字，再一个字一个字念代码。 */
  label?: string;
}

/** 大字的代码，分成几段好念好输。 */
export function CodeDisplay({ code, stale, label, className, style, ref }: CodeDisplayProps) {
  const words = useAccessWords().signIn;
  return (
    <span style={style} ref={ref} role="img" aria-label={`${label ?? words.code}：${[...code].join(" ")}`} className={cx("du-identity-code", className)} data-stale={stale || undefined}>
      {groupCode(code).map((part, at) => <span key={at}>{part}</span>)}
    </span>
  );
}

export interface DeviceCodeProps extends RootProps {
  code: string;
  /** 人要打开的网页。 */
  url: string;
  /** 已带上代码的网页，二维码用它。没有就用 url。 */
  fullUrl?: string;
  expiresAt?: Moment;
  /** 宿主说已经失效。不写就看 expiresAt。 */
  expired?: boolean;
  busy?: boolean;
  message?: string;
  onOpen?: (url: string) => void;
  onRenew?: () => void;
}

/** 设备码：在任何一台设备上打开网页，填上代码。过期后不会自己换，免得正照着输时变了。 */
export function DeviceCode({ code, url, fullUrl, expiresAt, expired, busy, message, onOpen, onRenew, className, style, ref }: DeviceCodeProps) {
  const words = useAccessWords().signIn, now = useAccessClock("second"), end = toTime(expiresAt);
  const stale = expired ?? (end !== undefined && end <= now);
  return (
    <div style={style} ref={ref} className={cx("du-identity-device-code", className)}>
      <ol>
        <li>
          <span>{words.openPage}</span>
          <div className="du-identity-acts">
            <code className="du-identity-url">{url.replace(/^https?:\/\//u, "")}</code>
            <CopyButton value={url} label={words.copyLink} />
            {onOpen && <Button size="sm" icon="external" disabled={stale} onClick={() => onOpen(fullUrl ?? url)}>{words.openHere}</Button>}
          </div>
        </li>
        <li>
          <span>{words.enterCode}</span>
          <div className="du-identity-acts"><CodeDisplay code={code} stale={stale} />{!stale && <CopyButton value={code} label={words.copyCode} />}</div>
        </li>
      </ol>
      {!stale && <div className="du-identity-device-code-scan"><QrCode value={fullUrl ?? url} label={words.scanLabel} size={124} /><small>{words.scan}</small></div>}
      <div className="du-identity-waiting" role="status">
        {stale ? <><Icon name="clock" size="md" /><span>{words.codeExpired}</span></> : <><Spinner size="sm" /><span>{message ?? words.waitingConfirm}</span>{end !== undefined && <TimeLeft to={end} say={words.codeLeft} />}</>}
        {onRenew && stale && <Button size="sm" variant="solid" icon="refresh" busy={busy} data-start="" onClick={onRenew}>{words.newCode}</Button>}
      </div>
    </div>
  );
}

export interface BrowserWaitProps extends RootProps {
  url: string;
  expiresAt?: Moment;
  message?: string;
  /** 网页最后给一段代码，要贴回来。 */
  onCode?: (code: string) => void;
  busy?: boolean;
  onOpen?: (url: string) => void;
}

/** 在浏览器里登录，等它回来。没弹出来、想换个浏览器、要贴回代码，都有路走。 */
export function BrowserWait({ url, expiresAt, message, onCode, busy, onOpen, className, style, ref }: BrowserWaitProps) {
  const words = useAccessWords().signIn, [code, setCode] = useState("");
  const send = () => { if (code.trim() && !busy) onCode?.(code.trim()); };
  return (
    <div style={style} ref={ref} className={cx("du-identity-browser", className)}>
      <div className="du-identity-waiting" role="status"><Spinner size="sm" /><span>{message ?? words.waitingBrowser}</span>{expiresAt !== undefined && <TimeLeft to={expiresAt} say={words.linkLeft} />}</div>
      <div className="du-identity-acts">
        <span className="du-identity-note">{words.notOpened}</span>
        {onOpen && <Button size="sm" variant="ghost" icon="external" onClick={() => onOpen(url)}>{words.openAgain}</Button>}
        <CopyButton value={url} variant="ghost">{words.copyLink}</CopyButton>
      </div>
      {onCode && (
        <div className="du-identity-paste">
          <TextField aria-label={words.pasteCode} placeholder={words.pasteCode} value={code} onChange={setCode} autoComplete="one-time-code" spellCheck={false}
            onKeyDown={(event) => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); send(); } }} />
          <Button busy={busy} disabled={!code.trim()} onClick={send}>{words.submitCode}</Button>
        </div>
      )}
    </div>
  );
}
