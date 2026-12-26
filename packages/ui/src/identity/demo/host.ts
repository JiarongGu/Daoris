// 一个假的宿主：只活在这一页里，不登录、不联网、不存密钥，刷新就回到开头。
// 形状和真的一样：每个操作返回 Promise，可能要等，可能不成；登录和配对由它一步步推进。换成真的，只换这个文件。
import { useEffect, useMemo, useState } from "react";
import { useLatestRef } from "../../foundation/hooks.ts";
import type {
  AccessRecord, Account, AccountHandlers, AccountRule, BrokenLink, CheckStep, Connector, ConnectorHandlers, CredentialHandlers, DeviceHandlers, Identity, IdentityHandlers, LinkedMethodHandlers, MemberHandlers,
  PairAttempt, PairHandlers, ProfileHandlers, ReconnectHandlers, SignInAttempt, SignInHandlers, SignInMethod,
} from "../index.ts";
import {
  DAY, MINUTE, accounts, checkSteps, credentials, devices, identities, invitations, library, libraryDraft, linked, members, profile, providers, records, rules, tickets,
} from "./data.ts";

/** 同时可能有三处在登录：连账号、已有的连接器、正在接的新连接器。 */
export type Slot = "account" | "library" | "tickets";
interface Check { steps: readonly CheckStep[]; running?: boolean; at?: number }

const seed = (now: number) => ({
  identities, current: "me", invitations: invitations(now), members: members(now), profile: profile(now), linked: linked(now),
  accounts: accounts(now), rules, credentials: credentials(now), devices: devices(now), records: records(now),
  library: library(now) as Connector | undefined, libraryDraft, libraryCheck: { steps: [] } as Check,
  tickets, ticketsCheck: { steps: [] } as Check, ticketsDone: false,
  attempts: {} as Partial<Record<Slot, SignInAttempt>>, pair: undefined as PairAttempt | undefined,
  /** 登录窗口：连哪一家，给哪个账号重新登录。 */
  login: { open: false, provider: null as string | null, account: undefined as string | undefined },
  pairing: false, later: [] as string[],
});
export type World = ReturnType<typeof seed>;
type Change = Partial<World>;

let count = 0;
const fresh = (kind: string) => `${kind}-${++count}`;
const letters = "BCDFGHJKMNPQRTVWXY346789";
const code = (length: number) => Array.from({ length }, () => letters[Math.floor(Math.random() * letters.length)]).join("");
const edit = <T extends { id: string }>(list: readonly T[], id: string, change: Partial<T>): T[] => list.map((one) => (one.id === id ? { ...one, ...change } : one));
const drop = <T extends { id: string }>(list: readonly T[], id: string): T[] => list.filter((one) => one.id !== id);
const healed = { state: "ready", error: undefined, waiting: undefined, expiresAt: undefined } as const;

export function useHost(failing: boolean) {
  const [world, setWorld] = useState<World>(() => seed(Date.now())), [round, setRound] = useState(0);
  const broken = useLatestRef(failing), now = useLatestRef(world), [timers] = useState(() => new Set<number>());
  useEffect(() => () => { for (const timer of timers) clearTimeout(timer); timers.clear(); }, [timers]);

  const host = useMemo(() => {
    const put = (change: (was: World) => Change) => setWorld((was) => ({ ...was, ...change(was) }));
    const after = (ms: number, run: () => void) => { const timer = window.setTimeout(() => { timers.delete(timer); run(); }, ms); timers.add(timer); };
    /** 办一件事：等一会儿，再成或不成。 */
    const act = (change: (was: World) => Change, ms = 500) => new Promise<void>((done, fail) => after(ms, () => { if (broken.current) fail(new Error("示例里的服务没有回应，什么都没有改。")); else { put(change); done(); } }));
    const note = (was: World, title: string, kind: string, icon: AccessRecord["icon"], more?: Partial<AccessRecord>): AccessRecord[] => [{ id: fresh("r"), at: Date.now(), title, kind, icon, by: was.profile.name, device: "书房的电脑", ...more }, ...was.records];

    /** 登录走到下一步。中途取消或换了一次的，后面的就不算了。 */
    const step = (slot: Slot, id: string, ms: number, change: Partial<SignInAttempt>, then?: () => void) => after(ms, () => {
      if (now.current.attempts[slot]?.id !== id) return;
      put((was) => ({ attempts: { ...was.attempts, [slot]: { ...was.attempts[slot]!, ...change } } }));
      then?.();
    });

    /** 这一次是给哪个账号重新登录。没有就是连一个新的。 */
    let target: string | undefined;
    const finished = (slot: Slot, method: SignInMethod, account: SignInAttempt["account"]) => put((was) => {
      if (slot === "library") return { library: was.library && { ...was.library, ...healed, account }, libraryDraft: { ...was.libraryDraft, scopes: [...new Set([...was.libraryDraft.scopes, "search"])] }, records: note(was, "补上了北窗资料库的授权", "授权", "shieldCheck") };
      if (slot === "tickets") return { tickets: { ...was.tickets, state: "ready", account }, records: note(was, "登录了票务台", "登录", "key") };
      const provider = was.attempts.account!.provider;
      if (target) return { accounts: edit(was.accounts, target, healed), records: note(was, `重新登录了“${was.accounts.find((one) => one.id === target)?.name}”`, "账号", "key") };
      const added: Account = { id: fresh("a"), provider, name: account?.name ?? "新账号", handle: account?.handle, plan: account?.plan, method: method.title, state: "ready", checkedAt: Date.now() };
      return { accounts: [...was.accounts, added], records: note(was, `连接了“${added.name}”`, "账号", "plug") };
    });

    const run = (slot: Slot, methodId: string, provider: string, methods: readonly SignInMethod[], values?: Readonly<Record<string, unknown>>) => {
      const method = methods.find((one) => one.id === methodId)!, id = fresh("s"), { kind } = method;
      const name = providers.find((one) => one.id === provider)?.name ?? (slot === "library" ? "北窗资料库" : "票务台");
      const who = kind === "secret" || kind === "form" ? { name: `${name} ${kind === "secret" ? "密钥" : "连接"}` } : { name: slot === "account" ? `${name} 新账号` : "林未", handle: "lin.new@example.com", plan: slot === "account" ? "专业版" : undefined };
      const done = () => step(slot, id, 1100, { phase: "done", account: who, message: undefined }, () => finished(slot, method, who));
      const check = (ms: number, message?: string) => step(slot, id, ms, { phase: "checking", message }, broken.current
        ? () => step(slot, id, 900, { phase: "failed", message: undefined, error: { title: "没有连上。", description: "示例里的服务没有回应，稍后再试。", raw: "connect ETIMEDOUT identity.example.com:443" } })
        : provider === "songyan" && kind === "device" ? () => step(slot, id, 900, { phase: "choosing", message: undefined, choices: [{ id: "solo", title: "个人", description: "专业版" }, { id: "team", title: "北窗工作室", description: "团队版 · 5 人" }, { id: "old", title: "旧工作区", unavailable: "已经停用" }] })
        : done);
      put((was) => ({ attempts: { ...was.attempts, [slot]: { id, provider, method: methodId, phase: "starting" } } }));
      if (kind === "secret") {
        const good = String(values?.secret ?? "").startsWith("sy-");
        step(slot, id, 300, { phase: "checking" }, good ? done : () => step(slot, id, 900, { phase: "failed", error: { title: "松烟不认这个密钥。", description: "可能复制时漏了几位，或已经停用。示例里以 sy- 开头的都能通过。" } }));
      } else if (kind === "device") {
        const given = code(8), url = "https://login.example.com/device";
        step(slot, id, 700, { phase: "waiting", code: given, url, fullUrl: `${url}?code=${given}`, expiresAt: Date.now() + 3 * MINUTE }, () => check(7000));
      } else if (kind === "browser") {
        const paste = provider === "kestrel";
        step(slot, id, 700, { phase: "waiting", url: `https://login.example.com/start?request=${code(6)}`, expiresAt: Date.now() + 10 * MINUTE, paste }, paste ? undefined : () => check(5000));
      } else if (kind === "import") check(300);
      else check(500, kind === "find" ? "找到了一个，正在试着跑一句。" : undefined);
    };

    const signIn = (slot: Slot): SignInHandlers => {
      const tried = () => now.current.attempts[slot], { library: shelf, tickets: ticket } = now.current;
      const methodsOf = (id: string) => (slot === "account" ? providers.find((one) => one.id === id)?.methods : (slot === "library" ? shelf : ticket)?.methods) ?? [];
      const methodNow = () => methodsOf(tried()!.provider).find((one) => one.id === tried()!.method)!;
      const clear = () => put((was) => ({ attempts: { ...was.attempts, [slot]: undefined } }));
      return {
        onStart: ({ provider, method, values, account }) => { target = account; run(slot, method, provider, methodsOf(provider), values); },
        // 真的宿主在这里交给系统浏览器。示例哪里也不去。
        onOpenLink: () => undefined,
        onRenew: () => {
          const attempt = tried();
          if (!attempt) return;
          // 密钥没有留下来，所以回到填写的地方，不替人再试一遍。
          if (["secret", "form"].includes(methodNow().kind)) clear(); else run(slot, attempt.method, attempt.provider, methodsOf(attempt.provider));
        },
        onCode: (attempt, typed) => new Promise<void>((done, fail) => after(700, () => {
          if (typed.length < 6) return fail(new Error("代码不对，请回网页再看一眼。示例里六位以上都行。"));
          done();
          const method = methodNow(), who = { name: "Kestrel 新账号", handle: "lin.new@example.com" };
          step(slot, attempt, 0, { phase: "checking" }, () => step(slot, attempt, 1000, { phase: "done", account: who }, () => finished(slot, method, who)));
        })),
        onChoose: (attempt, choice) => {
          const picked = tried()?.choices?.find((one) => one.id === choice), who = { name: `松烟 · ${picked?.title ?? ""}`, handle: "lin.new@example.com", plan: picked?.id === "team" ? "团队版" : "专业版" };
          step(slot, attempt, 500, { phase: "done", account: who }, () => finished(slot, methodNow(), who));
        },
        onCancel: clear,
        onFinish: () => { clear(); put((was) => ({ login: { ...was.login, open: false } })); },
      };
    };

    const openLogin = (provider: string | null, account?: string) => put((was) => ({ login: { open: true, provider, account }, attempts: { ...was.attempts, account: undefined } }));

    const own = (id: string) => now.current.accounts.find((one) => one.id === id);
    const account: AccountHandlers = {
      onAdd: (provider) => openLogin(provider ?? null),
      onSignIn: (id) => openLogin(own(id)!.provider, id),
      onSignOut: (id) => act((was) => ({ accounts: edit(was.accounts, id, { state: "signed-out", using: undefined, error: undefined }), records: note(was, `退出了“${own(id)?.name}”`, "账号", "logout") })),
      onCheck: (id) => act((was) => ({ accounts: edit(was.accounts, id, { checkedAt: Date.now(), ...(["failed", "unreachable"].includes(own(id)!.state) ? healed : {}) }) }), 900),
      onEnable: (id, on) => act((was) => ({ accounts: edit(was.accounts, id, { enabled: on }) }), 250),
      onRename: (id, name) => act((was) => ({ accounts: edit(was.accounts, id, { name }) }), 300),
      onRemove: (id) => act((was) => ({ accounts: drop(was.accounts, id), records: note(was, `移除了“${own(id)?.name}”`, "账号", "trash") })),
      onMove: (id, to) => put((was) => {
        const one = own(id)!, mine = was.accounts.filter((each) => each.provider === one.provider && each.id !== id);
        mine.splice(to, 0, one);
        return { accounts: was.accounts.map((each) => (each.provider === one.provider ? mine.shift()! : each)) };
      }),
    };

    const connector = (which: "library" | "tickets"): ConnectorHandlers => {
      const slot = which === "library" ? "libraryCheck" : "ticketsCheck";
      return {
        onSignIn: () => run("library", "browser", "library", now.current.library?.methods ?? []),
        onSignOut: () => act((was) => ({ library: was.library && { ...was.library, state: "signed-out", account: undefined, error: undefined } })),
        onRemove: () => act((was) => ({ library: undefined, records: note(was, "移除了北窗资料库", "授权", "trash") })),
        onSave: (draft) => act((was) => (which === "library"
          // 新密钥存进钥匙串之后，只留结尾给界面看。
          ? { library: typeof draft.values.secret === "string" ? { ...was.library!, fields: edit(was.library!.fields!, "secret", { saved: `····${draft.values.secret.slice(-4)}` }) } : was.library, libraryDraft: { ...draft, values: { ...draft.values, secret: undefined } }, records: note(was, "改了北窗资料库的配置", "授权", "sliders") }
          : { ticketsDone: true, records: note(was, "接入了票务台", "授权", "plug") }), 800),
        onFix: (step) => put((was) => ({ [slot]: { ...was[slot], steps: edit(was[slot].steps, step, { state: "passed", description: "已补上", fix: undefined }) } })),
        onCheck: (draft) => {
          put(() => ({ [slot]: { steps: edit(checkSteps, "reach", { state: "running" }), busy: true } }));
          const lacks = which === "library" && !draft.scopes.includes("search");
          checkSteps.forEach((one, at) => after(500 * (at + 1), () => put((was) => {
            const next = checkSteps[at + 1], last = !next;
            let steps = edit(was[slot].steps, one.id, one.id === "scopes" && lacks ? { state: "warned", description: "搜索用不了，其他都可以。", fix: { id: "ignore", label: "知道了" } } : one.id === "reach" && broken.current ? { state: "failed", description: "没有回应。看看地址对不对，或稍后再试。" } : { state: was[slot].steps[0]?.state === "failed" ? "skipped" : "passed", took: 40 + at * 65 });
            if (next) steps = edit(steps, next.id, { state: "running" });
            return { [slot]: { steps, busy: !last, ...(last ? { at: Date.now() } : {}) } };
          })));
        },
      };
    };

    const elsewhere = () => new Promise<void>((_, fail) => after(200, () => fail(new Error("真的宿主会在这里换一个页面，示例到此为止。"))));
    const identity: IdentityHandlers = {
      onSwitch: (id) => act((was) => ({ current: id, identities: edit(was.identities, id, { unread: undefined }) }), 600),
      onPrefer: (id) => act((was) => ({ identities: was.identities.map((one) => ({ ...one, preferred: one.id === id })) }), 250),
      onVerify: (id) => act((was) => ({ identities: edit(was.identities, id, { blocked: undefined }), current: id, records: note(was, "通过了临江出版的验证", "登录", "shieldCheck") }), 1200),
      onLeave: (id) => act((was) => ({ identities: drop(was.identities, id), current: was.current === id ? "me" : was.current })),
      onAccept: (id) => act((was) => {
        const from = was.invitations.find((one) => one.id === id)!, added: Identity = { id: fresh("o"), name: from.organization, kind: "organization", role: from.role, members: from.members };
        return { invitations: drop(was.invitations, id), identities: [...was.identities, added] };
      }),
      onDecline: (id) => act((was) => ({ invitations: drop(was.invitations, id) }), 300),
      onCreate: (values) => act((was) => ({ identities: [...was.identities, { id: fresh("o"), name: String(values.name), kind: "organization", role: "所有者", members: 1, soleOwner: true }] }), 800),
      onJoin: () => new Promise<void>((_, fail) => after(700, () => fail(new Error("没有这个邀请码。示例里没有能用的码。")))),
      onManage: elsewhere, onAdd: elsewhere, onSignOut: elsewhere,
    };

    const member: MemberHandlers = {
      onInvite: (handles, role) => act((was) => ({ members: [...was.members, ...handles.map((handle) => ({ id: fresh("m"), name: handle, handle, role, state: "invited" as const, invitedAt: Date.now() }))] })),
      onRoleChange: (id, role) => act((was) => ({ members: edit(was.members, id, { role }) })),
      onResend: (id) => act((was) => ({ members: edit(was.members, id, { invitedAt: Date.now() }) })),
      onRemove: (id) => act((was) => ({ members: drop(was.members, id) })),
      onSuspend: (id, on) => act((was) => ({ members: edit(was.members, id, { state: on ? "suspended" : "active" }) })),
    };

    const device: DeviceHandlers = {
      onAdd: () => put(() => ({ pairing: true, pair: undefined })),
      onRename: (id, name) => act((was) => ({ devices: edit(was.devices, id, { name }) })),
      onTrust: (id, on) => act((was) => ({ devices: edit(was.devices, id, { trusted: on }) })),
      onSignOut: (id) => act((was) => ({ devices: drop(was.devices, id), records: note(was, `让“${was.devices.find((one) => one.id === id)?.name}”退出了登录`, "设备", "logout") })),
      onSignOutOthers: (ids) => act((was) => ({ devices: was.devices.filter((one) => !ids.includes(one.id)), records: note(was, `让 ${ids.length} 台设备退出了登录`, "设备", "logout") })),
      onApprove: (id) => act((was) => ({ devices: edit(was.devices, id, { state: "online", seenAt: Date.now() }), records: note(was, "放行了一台新设备", "设备", "check") })),
      onDeny: (id) => act((was) => ({ devices: edit(was.devices, id, { state: "blocked" }), records: note(was, "拦下了一台新设备", "设备", "ban") })),
      onUnblock: (id) => act((was) => ({ devices: edit(was.devices, id, { state: "offline", seenAt: Date.now() }) })),
    };

    const walk = (id: string, ms: number, change: Partial<PairAttempt>, then?: () => void) => after(ms, () => {
      if (now.current.pair?.id !== id) return;
      put((was) => ({ pair: { ...was.pair!, ...change } }));
      then?.();
    });
    const guest = { name: "新平板", kind: "tablet" as const, system: "平板版", place: "苏州" }, home = { name: "工作室的电脑", kind: "desktop" as const, system: "桌面版" };
    const meet = (id: string, side: PairAttempt["side"], ms: number) => walk(id, ms, { phase: "matching", match: String(100 + Math.floor(Math.random() * 900)), device: side === "offer" ? guest : home });
    const begin = (side: PairAttempt["side"]) => {
      const id = fresh("p"), given = code(8);
      put(() => ({ pair: { id, side, phase: "starting" } }));
      if (side === "offer") walk(id, 500, { phase: "waiting", code: given, url: `https://pair.example.com/${given}`, expiresAt: Date.now() + 2 * MINUTE }, () => meet(id, side, 6000));
      else meet(id, side, 900);
    };
    const pair: PairHandlers = {
      onStart: begin,
      onRenew: () => begin(now.current.pair?.side ?? "offer"),
      onJoinNearby: () => begin("join"),
      onJoin: (typed) => (typed.startsWith("X") ? new Promise<void>((_, fail) => after(600, () => fail(new Error("没有这个代码。示例里不以 X 开头的都行。")))) : begin("join")),
      onMatch: (id, same) => (same
        ? walk(id, 400, { phase: "granting" }, () => { if (now.current.pair?.side === "join") walk(id, 3000, { phase: "done" }); })
        : walk(id, 200, { phase: "failed", error: { title: "已经中断，没有给出任何权限。", description: "数字不一样，说明连上的不是你手里的那台。换个网络再试。" } })),
      onGrant: (_, name, given) => act((was) => ({
        pair: { ...was.pair!, phase: "done", device: { ...guest, name } },
        devices: [...was.devices, { id: fresh("d"), ...guest, name, state: "online", seenAt: Date.now(), addedAt: Date.now(), abilities: given.length > 1 ? ["查看", "回复"] : ["查看"] }],
        records: note(was, `配对了“${name}”`, "设备", "plug"),
      }), 800),
      onCancel: () => put(() => ({ pair: undefined })),
      onFinish: () => put(() => ({ pair: undefined, pairing: false })),
    };

    const again = (link: string, how: "onCheck" | "onSignIn") => (own(link) ? account[how]!(link) : run("library", "browser", "library", now.current.library?.methods ?? []));
    const reconnect: ReconnectHandlers = {
      onReconnect: (link) => again(link, "onSignIn"),
      onCheck: (link) => again(link, "onCheck"),
      onSwitch: (link) => act((was) => ({ accounts: edit(was.accounts, link, { waiting: undefined }), later: [...was.later, link] })),
      onLater: (link) => put((was) => ({ later: [...was.later, link] })),
    };

    const answer = (record: string, mine: boolean) => act((was) => ({
      records: mine ? edit(was.records, record, { unusual: false }) : note({ ...was, records: edit(was.records, record, { unusual: false }) }, "拦下了那台设备，并请你换一次密钥", "设备", "ban"),
      devices: mine ? was.devices : was.devices.map((one) => (one.state === "pending" ? { ...one, state: "blocked" } : one)),
    }));

    return {
      signIn, account, connector, identity, member, device, pair, reconnect, answer, openLogin,
      setLogin: (change: Partial<World["login"]>) => put((was) => ({ login: { ...was.login, ...change } })),
      setPairing: (pairing: boolean) => put(() => ({ pairing })),
      rule: (rule: AccountRule) => act((was) => ({ rules: [...was.rules.filter((one) => one.place !== rule.place || one.provider !== rule.provider), rule] }), 300),
      credential: {
        // 真的宿主把原文放进钥匙串，只把结尾给界面。
        onAdd: (values) => act((was) => ({ credentials: [...was.credentials, { id: fresh("c"), name: String(values.name), provider: String(values.provider), tail: String(values.secret).slice(-4), kind: "API 密钥", store: "系统钥匙串", state: "unchecked", createdAt: Date.now() }], records: note(was, `添加了密钥“${String(values.name)}”`, "密钥", "key") })),
        onReplace: (id, secret) => act((was) => ({ credentials: edit(was.credentials, id, { tail: secret.slice(-4), state: "ready", expiresAt: undefined }), records: note(was, "换了一个密钥", "密钥", "key") })),
        onCheck: (id) => act((was) => ({ credentials: edit(was.credentials, id, { state: "ready" }) })),
        onRename: (id, name) => act((was) => ({ credentials: edit(was.credentials, id, { name: name }) })),
        onRemove: (id) => act((was) => ({ credentials: drop(was.credentials, id) })),
      } satisfies CredentialHandlers,
      profile: {
        onRename: (name) => act((was) => ({ profile: { ...was.profile, name } })),
        onPictureChange: (file) => act((was) => ({ profile: { ...was.profile, picture: file ? URL.createObjectURL(file) : undefined } })),
      } satisfies ProfileHandlers,
      link: {
        onAdd: () => act((was) => ({ linked: [...was.linked, { id: fresh("l"), title: "手机号", icon: "monitor", handle: "138 0000 0000", addedAt: Date.now() }] })),
        onRemove: (method) => act((was) => ({ linked: drop(was.linked, method) })),
      } satisfies LinkedMethodHandlers,
      grave: () => act(() => ({}), 700),
      moreRecords: () => act((was) => ({ records: [...was.records, { id: fresh("r"), at: Date.now() - (9 + was.records.length) * DAY, title: "登录了书房的电脑", kind: "登录", icon: "monitor", by: "林未" }] })),
      setupAgain: () => put(() => ({ tickets, ticketsCheck: { steps: [] }, ticketsDone: false, attempts: {} })),
      empty: () => { put(() => ({ accounts: [], credentials: [], invitations: [], records: [], library: undefined, later: [] })); setRound((was) => was + 1); },
      reset: () => { for (const timer of timers) clearTimeout(timer); timers.clear(); setWorld(seed(Date.now())); setRound((was) => was + 1); },
    };
  }, [broken, now, timers]);
  return { ...host, world, round };
}
export type Host = ReturnType<typeof useHost>;

/** 断开的连接不另存一份，从账号和连接器里看出来。 */
export function brokenLinks({ accounts: list, library: shelf }: World): BrokenLink[] {
  const ready = (provider: string) => list.filter((one) => one.provider === provider && one.state === "ready").map((one) => ({ id: one.id, name: one.name, description: one.plan }));
  return [
    ...list.filter((one) => one.enabled !== false && !["ready", "signed-out"].includes(one.state)).map((one): BrokenLink => ({
      id: one.id, name: one.name, kind: "账号", hue: providers.find((each) => each.id === one.provider)?.hue, state: one.state, since: one.checkedAt, freeAt: one.freeAt, expiresAt: one.expiresAt, error: one.error, waiting: one.waiting,
      instead: one.provider === "kestrel" ? ready("songyan") : ready(one.provider),
    })),
    ...(shelf && shelf.state !== "ready" ? [{ id: shelf.id, name: shelf.name, kind: "连接器", icon: shelf.icon, hue: shelf.hue, state: shelf.state, since: shelf.checkedAt, error: shelf.error } satisfies BrokenLink] : []),
  ];
}
