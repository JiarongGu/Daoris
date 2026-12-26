import { useState } from "react";
import {
  AccessHistory, AccountDetail, AccountList, AccountRules, ConnectAccount, ConnectDialog, ConnectorSettings, ConnectorSetup, ConsentPanel, CredentialList, DangerZone, DeviceList, IdentityList, LinkedMethods, MemberList, Pairing,
  ProfileCard, ReconnectList, SetupChecklist, SetupFlow, SignIn, SignInDialog, StartPage, type MethodBodyProps,
} from "../index.ts";
import { Button, Dialog, Empty, InlineMessage, RadioGroup, Segmented, Switch, TextField } from "../parts/shared.ts";
import { abilities, credentialFields, organizationFields, places, providers, recognize, roles } from "./data.ts";
import { brokenLinks, type Host } from "./host.ts";

/** 一种内置里没有的登录方法。宿主写自己的画面，等待、成功与失败照旧。 */
function FindLocal({ attempt, busy, start }: MethodBodyProps) {
  if (attempt) return <InlineMessage tone="info">{attempt.message ?? "正在看这台电脑上有什么……"}</InlineMessage>;
  return <div className="du-identity-demo-stack"><p>只看几个常用的位置，不读你的文件。</p><div><Button variant="solid" icon="search" data-start="" busy={busy} onClick={() => start()}>找一找</Button></div></div>;
}
const renderers = { find: FindLocal };

export function Login({ host }: { host: Host }) {
  const { login, attempts, accounts } = host.world, target = accounts.find((one) => one.id === login.account), provider = providers.find((one) => one.id === login.provider);
  const connected = Object.fromEntries(providers.map((one) => [one.id, accounts.filter((account) => account.provider === one.id).length])), shared = { attempt: attempts.account, onEvent: host.signIn("account"), renderers, recognize };
  return target && provider
    ? <SignInDialog open={login.open} onOpenChange={(open) => host.setLogin({ open })} provider={provider} account={target} {...shared} />
    : <ConnectDialog open={login.open} onOpenChange={(open) => host.setLogin({ open })} providers={providers} provider={login.provider} onProviderChange={(next) => host.setLogin({ provider: next })} connected={connected} {...shared} />;
}

export function PairDialog({ host }: { host: Host }) {
  const { pairing, pair } = host.world;
  return <Dialog open={pairing} onOpenChange={(open) => { host.setPairing(open); if (!open) host.pair({ type: "cancel", attempt: pair?.id ?? "" }); }} title="添加设备" width="md">
    <Pairing attempt={pair} onEvent={host.pair} abilities={abilities} usual={["reply"]} nearby={[{ id: "near", name: "工作室的电脑", kind: "desktop", description: "在同一个网络里" }]} />
  </Dialog>;
}

export function FirstRun({ host, onEnter }: { host: Host; onEnter: (page: "accounts" | "connectors" | "devices") => void }) {
  const { world } = host, [stage, setStage] = useState<"welcome" | "steps" | "ready">("welcome"), [step, setStep] = useState("account"), [provider, setProvider] = useState<string | null>(null);
  const [name, setName] = useState("书房的电脑"), [trusted, setTrusted] = useState(true), [who, setWho] = useState(world.current), [before] = useState(world.accounts.length), [hidden, setHidden] = useState(false);
  const linked = world.accounts.length > before;
  if (stage === "welcome") return (
    <StartPage title="从哪里开始？" description="连上一个账号就能用。账号留在这台电脑上，随时可以换。"
      choices={[{ id: "account", title: "连一个账号", description: "用订阅登录，或用自己的密钥。", icon: "plug" }, { id: "device", title: "从另一台设备接过来", description: "那边已经登录过，配对就好。", icon: "monitor" }, { id: "look", title: "先随便看看", description: "不登录，示例内容都能翻。", icon: "eye" }]}
      onEvent={({ choice }) => { if (choice === "device") host.setPairing(true); else setStage(choice === "look" ? "ready" : "steps"); }} footer="以后都能在设置里改。" />
  );
  if (stage === "steps") return (
    <SetupFlow current={step} leavable finishLabel="开始使用"
      onEvent={(event) => { if (event.type === "step") setStep(event.step); else if (event.type === "skip") setStep(event.step === "account" ? "identity" : "device"); else setStage(event.type === "leave" ? "welcome" : "ready"); }}
      steps={[
        { id: "account", title: "连一个账号", description: "回答问题的是它。以后可以再加别的。", optional: !linked, ownNext: !linked || !!world.attempts.account, state: linked ? "done" : undefined, content: linked && !world.attempts.account
          ? <InlineMessage tone="success">已经连上“{world.accounts.at(-1)?.name}”。</InlineMessage>
          : <ConnectAccount providers={providers} provider={provider} onProviderChange={setProvider} attempt={world.attempts.account} renderers={renderers} recognize={recognize} finishLabel="下一步" onEvent={(event) => { host.signIn("account")(event); if (event.type === "finish") setStep("identity"); }} /> },
        { id: "identity", title: "用哪个身份", description: "每个身份的对话和项目互相分开。", content: <RadioGroup layout="cards" aria-label="身份" value={who} onChange={setWho} options={world.identities.map((one) => ({ value: one.id, label: one.name, description: one.blocked ?? (one.kind === "personal" ? "只有你自己" : `${one.members} 位成员`), disabled: !!one.blocked }))} /> },
        { id: "device", title: "这台电脑", description: "别的设备上会看到这个名字。", content: <div className="du-identity-demo-stack"><TextField aria-label="这台电脑的名字" value={name} onChange={setName} /><Switch label="下次不用再确认" description="公用的电脑请关掉。" checked={trusted} onChange={setTrusted} side /></div>, blocked: name.trim() ? undefined : "先起个名字" },
      ]} />
  );
  return (
    <div className="du-identity-demo-stack">
      {hidden ? <Empty title="设置清单已收起" actions={<Button onClick={() => setHidden(false)}>再打开</Button>} /> : <SetupChecklist onEvent={(event) => {
        if (event.type === "dismiss") setHidden(true);
        else onEnter(event.item === "account" ? "accounts" : event.item === "tool" ? "connectors" : "devices");
      }} items={[
        { id: "account", title: "连一个账号", description: "没有账号，就只能看示例。", done: linked, label: "去连接" },
        { id: "tool", title: "接上一个常用的工具", description: "比如资料库或日历。", done: world.ticketsDone, optional: true },
        { id: "device", title: "在手机上也能看", done: world.devices.length > 5, optional: true, label: "配对手机" },
      ]} />}
      <div><Button variant="ghost" icon="arrowLeft" onClick={() => setStage("welcome")}>回到欢迎页</Button></div>
    </div>
  );
}

export function People({ host }: { host: Host }) {
  const { world } = host, here = world.identities.find((one) => one.id === world.current);
  return (
    <div className="du-identity-demo-stack">
      <IdentityList identities={world.identities} current={world.current} invitations={world.invitations} createFields={organizationFields} joinable onEvent={host.identity} />
      {here?.kind === "organization"
        ? <MemberList members={world.members} roles={roles} editable={here.role === "所有者"} seats={{ used: world.members.length, total: 8 }} checkHandle={(handle) => (/^\S+@\S+\.\S+$/u.test(handle) ? undefined : "不像邮箱")} onEvent={host.member} />
        : <>
          <ProfileCard profile={world.profile} onEvent={host.profile} />
          <LinkedMethods methods={world.linked} onEvent={host.link} options={[{ id: "phone", title: "手机号", description: "收一条短信", icon: "monitor" }, { id: "work", title: "公司统一登录", unavailable: "要由组织打开" }]} />
          <DangerZone onEvent={host.grave} items={[
            { id: "export", title: "带走我的全部资料", description: "整理好之后通知你来取。", label: "申请导出", tone: "neutral" },
            { id: "delete", title: "删除账户", description: "对话、项目和连接都会删除，收不回来。", label: "删除账户", word: "删除", blocked: world.identities.some((one) => one.soleOwner) ? "你还是北窗工作室唯一的所有者" : undefined },
          ]} />
        </>}
    </div>
  );
}

export function Accounts({ host }: { host: Host }) {
  const { world } = host, [seen, setSeen] = useState<string>(), one = world.accounts.find((account) => account.id === seen), provider = one && providers.find((each) => each.id === one.provider);
  return (
    <div className="du-identity-demo-stack">
      <AccountList providers={providers} accounts={world.accounts} onEvent={host.account} onOpen={setSeen}>{(account) => account.id === "private" && <small>用量放在这里，由“运行与调度”那一组来画。</small>}</AccountList>
      <AccountRules providers={providers} accounts={world.accounts} places={places} rules={world.rules} onEvent={host.rule} refuse={(place, account) => (place.id === "me" && account.owner ? "工作室的账号不能用在个人项目" : undefined)} />
      <CredentialList credentials={world.credentials} providers={providers} addFields={credentialFields} recognize={recognize} store="系统钥匙串" onEvent={host.credential} />
      <Dialog open={!!one} onOpenChange={(open) => { if (!open) setSeen(undefined); }} title="账号详情" width="md">{one && provider && <AccountDetail provider={provider} account={one} onEvent={host.account} />}</Dialog>
    </div>
  );
}

export function Connectors({ host }: { host: Host }) {
  const { world } = host, { library, tickets, attempts } = world, [view, setView] = useState<"have" | "new" | "ask">("have"), [question, setQuestion] = useState(0), [answer, setAnswer] = useState<string>();
  return (
    <div className="du-identity-demo-stack">
      <Segmented aria-label="看哪一种" value={view} onChange={setView} options={[{ value: "have", label: "已经接好的" }, { value: "new", label: "接一个新的" }, { value: "ask", label: "来要权限的" }]} />
      {view === "have" && (library ? <>
        <ConnectorSettings connector={library} saved={world.libraryDraft} check={world.libraryCheck} onEvent={host.connector("library")} />
        <Dialog open={!!attempts.library} onOpenChange={(open) => { if (!open) host.signIn("library")({ type: "cancel", attempt: attempts.library?.id ?? "" }); }} title={`登录${library.name}`} width="sm">
          <SignIn hideHeader provider={{ id: "library", name: library.name, icon: library.icon, methods: library.methods ?? [] }} attempt={attempts.library} onEvent={host.signIn("library")} />
        </Dialog>
      </> : <Empty title="还没有接好的" description="从旁边接一个新的。" actions={<Button onClick={() => setView("new")}>接一个新的</Button>} />)}
      {view === "new" && (world.ticketsDone
        ? <Empty art="done" title="票务台接好了" description="以后可以在“已经接好的”里改。" actions={<Button onClick={host.setupAgain}>再走一遍</Button>} />
        : <ConnectorSetup key={host.round} connector={tickets} attempt={attempts.tickets} onSignIn={host.signIn("tickets")} check={world.ticketsCheck} onEvent={host.connector("tickets")} onCancel={() => setView("have")} />)}
      {view === "ask" && <>
        <ConsentPanel key={question} requester={question % 2 ? { name: "排期助手", icon: "calendar", hue: 8, by: "潮汐影像馆", verified: true } : { name: "词句检查", icon: "edit", hue: 3 }} target={{ name: "北窗资料库", icon: "book", hue: 4 }}
          scopes={library?.scopes ?? abilities} asked={question % 2 ? ["read", "search", "edit"] : ["read", "comment", "share"]} granted={question % 2 ? ["read", "search"] : undefined}
          reason={question % 2 ? "要把确定的场次写回排期表。" : "想在文档里直接标出错字。"} accounts={[{ id: "me", name: "林未", handle: "lin@studio.example.com" }, { id: "press", name: "临江出版", unavailable: "需要先验证" }]}
          places={places.slice(1).toReversed()} durations={[{ id: "once", label: "只这一次" }, { id: "week", label: "7 天" }, { id: "always", label: "直到我收回" }]}
          onEvent={(event) => new Promise<void>((done) => { setTimeout(() => { setAnswer(event.type === "deny" ? "拒绝了，什么都没给。" : `允许了 ${event.scopes.length} 项。`); done(); }, 500); })} />
        <div className="du-identity-demo-line"><Button size="sm" onClick={() => { setQuestion(question + 1); setAnswer(undefined); }}>换一个来问的</Button>{answer && <InlineMessage tone="success">{answer}</InlineMessage>}</div>
      </>}
    </div>
  );
}

export function Devices({ host }: { host: Host }) {
  return <DeviceList devices={host.world.devices} addable onEvent={host.device} />;
}

export function Upkeep({ host }: { host: Host }) {
  return (
    <div className="du-identity-demo-stack">
      <ReconnectList links={brokenLinks(host.world)} onEvent={host.reconnect} />
      <AccessHistory records={host.world.records} onEvent={host.record} onLoadMore={host.moreRecords} />
    </div>
  );
}
