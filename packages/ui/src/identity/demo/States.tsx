// 停在某一刻的样子。活的示例里要等或要碰运气才见得到的，都在这里。
import { useMemo, type ReactNode } from "react";
import { WordsProvider } from "../../foundation/words.tsx";
import {
  AccessProvider, ConnectionCheck, Handle, LinkStatus, Pairing, ReconnectNotice, SecretField, SecretOnce, SignIn, linkLook, type BrokenLink, type LinkState, type PairAttempt, type PairHandlers, type ReconnectHandlers, type SignInAttempt, type SignInHandlers,
} from "../index.ts";
import { HOUR, MINUTE, abilities, checkSteps, providers, recognize } from "./data.ts";

const nothing = () => undefined;
const signs: SignInHandlers = { onStart: nothing, onOpenLink: nothing, onCode: nothing, onChoose: nothing, onRenew: nothing, onCancel: nothing, onFinish: nothing };
const pairs: PairHandlers = { onStart: nothing, onJoin: nothing, onMatch: nothing, onGrant: nothing, onRenew: nothing, onCancel: nothing, onFinish: nothing };
const links: ReconnectHandlers = { onReconnect: nothing, onCheck: nothing, onSwitch: nothing };

function Sample({ title, note, wide, children }: { title: string; note?: string; wide?: boolean; children: ReactNode }) {
  return <figure className="du-identity-demo-sample" data-wide={wide || undefined}><figcaption><b>{title}</b>{note && <span>{note}</span>}</figcaption>{children}</figure>;
}

export function StateGallery() {
  const now = useMemo(() => Date.now(), []), [songyan, kestrel] = providers as [typeof providers[number], typeof providers[number]];
  const sign = (phase: SignInAttempt["phase"], more: Partial<SignInAttempt> = {}): SignInAttempt => ({ id: "s", provider: "songyan", method: "device", phase, ...more });
  const pair = (phase: PairAttempt["phase"], more: Partial<PairAttempt> = {}): PairAttempt => ({ id: "p", side: "offer", phase, device: { name: "新平板", kind: "tablet", system: "平板版", place: "苏州" }, ...more });
  const link = (state: LinkState, more: Partial<BrokenLink> = {}): BrokenLink => ({ id: state, name: "Kestrel 团队", state, ...more });
  const device = { code: "KQ7TWX4M", url: "https://login.example.com/device", fullUrl: "https://login.example.com/device?code=KQ7TWX4M" };
  return (
    <AccessProvider now={now}>
      <div className="du-identity-demo-gallery">
        <Sample wide title="十三种处境" note="每种有自己的图形，不靠颜色也分得清。"><div className="du-identity-demo-line">{(Object.keys(linkLook) as LinkState[]).map((state) => <LinkStatus key={state} state={state} />)}</div></Sample>
        <Sample title="等着输设备码"><SignIn hideHeader provider={songyan} attempt={sign("waiting", { ...device, expiresAt: now + 2 * MINUTE + 41_000 })} {...signs} /></Sample>
        <Sample title="设备码过期" note="不会自己换，免得正照着输时变了。"><SignIn hideHeader provider={songyan} attempt={sign("expired", device)} {...signs} /></Sample>
        <Sample title="等浏览器，要贴回代码"><SignIn hideHeader provider={kestrel} attempt={{ ...sign("waiting", { url: "https://login.example.com/start", paste: true }), provider: "kestrel", method: "browser" }} {...signs} /></Sample>
        <Sample title="没登录成"><SignIn hideHeader provider={songyan} attempt={sign("failed", { error: { title: "这个账号没有可用的订阅。", description: "换一个账号，或改用自带密钥。", raw: "403 plan_required" } })} {...signs} /></Sample>
        <Sample title="选工作区"><SignIn hideHeader provider={songyan} attempt={sign("choosing", { choices: [{ id: "a", title: "个人", description: "专业版" }, { id: "b", title: "北窗工作室", description: "团队版" }] })} {...signs} /></Sample>
        <Sample title="连上了"><SignIn hideHeader provider={songyan} attempt={sign("done", { account: { name: "林未", handle: "lin@example.com", plan: "专业版" } })} {...signs} /></Sample>
        <Sample title="核对数字"><Pairing attempt={pair("matching", { match: "482" })} {...pairs} /></Sample>
        <Sample title="给新设备权限"><Pairing attempt={pair("granting")} {...pairs} abilities={abilities} usual={["reply"]} /></Sample>
        <Sample title="显示配对代码" wide><Pairing attempt={pair("waiting", { code: "RT4WKX9B", url: "https://pair.example.com/RT4WKX9B", expiresAt: now + MINUTE })} {...pairs} /></Sample>
        <Sample title="密钥格子" note="已存的只露结尾；认得出是哪家的；看得出没复制全。">
          <div className="du-identity-demo-stack"><SecretField aria-label="已存的" saved="····9f2c" store="系统钥匙串" value={undefined} onChange={nothing} /><SecretField aria-label="认出来" value="sy-demo-0000" recognize={recognize} onChange={nothing} /><SecretField aria-label="没复制全" value="sy-demo 00" onChange={nothing} /></div>
        </Sample>
        <Sample title="只显示一次的密钥"><SecretOnce secret="demo-only-5b1f-93c2-not-a-real-key" onDone={nothing} /></Sample>
        <Sample title="检查停在一步"><ConnectionCheck checkedAt={now - MINUTE} onRun={nothing} onFix={nothing} steps={[{ ...checkSteps[0]!, state: "passed", took: 48 }, { ...checkSteps[1]!, state: "failed", description: "令牌已经停用。", fix: { id: "key", label: "换一个令牌" } }, { ...checkSteps[2]!, state: "skipped" }, { ...checkSteps[3]!, state: "skipped" }]} /></Sample>
        <Sample title="就地提醒" note="横幅、卡片和一行，同一条数据。">
          <div className="du-identity-demo-stack">
            <ReconnectNotice variant="banner" link={link("expired", { waiting: 3, instead: [{ id: "x", name: "私人订阅" }] })} {...links} onLater={nothing} />
            <ReconnectNotice link={link("limited", { freeAt: now + 2 * HOUR })} {...links} />
            <ReconnectNotice variant="line" link={link("unreachable")} {...links} />
            <ReconnectNotice link={link("renewing")} {...links} />
          </div>
        </Sample>
        <Sample title="遮住邮箱" note="录屏时用，按一下只露这一个。"><AccessProvider conceal><Handle>lin@studio.example.com</Handle></AccessProvider></Sample>
        <Sample title="换成英文"><WordsProvider locale="en"><SignIn hideHeader provider={songyan} attempt={sign("waiting", { ...device, expiresAt: now + MINUTE })} {...signs} /></WordsProvider></Sample>
      </div>
    </AccessProvider>
  );
}
