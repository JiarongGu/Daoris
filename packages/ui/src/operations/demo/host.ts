// 一个假的宿主：只活在这一页里，不连接任何服务，刷新就回到开头。
// 它和真的宿主长得一样：每个操作返回 Promise，可能要等，可能不成；世界自己也在往前走。换成真的，只需要换掉这个文件。
import { useEffect, useMemo, useRef, useState } from "react";
import { toWall } from "../core/dates.ts";
import { isLive } from "../core/lifecycle.ts";
import type { CrewRole } from "../core/crew.ts";
import type { GiveBackDraft } from "../manual/Manual.tsx";
import type { ScheduleDraft } from "../schedule/Editor.tsx";
import type { SwitchRequest } from "../switching/Switch.tsx";
import type { MoveRequest } from "../environment/MoveDialog.tsx";
import type { AlertData, BackgroundItem, FailureData, LinkState, Pairing, Phase, RemoteDevice, RewindScope, RunAct, RunData, SetupStep } from "../types.ts";
import {
  handoff, loopAttempts, placeOf, review, seedAccounts, seedAlerts, seedBackground, seedCheckpoints, seedDevices, seedFailure, seedLegs, seedRoles, seedRounds, seedRuns, seedSchedules, seedStages, seedVerdicts, setupSteps, team,
} from "./data.ts";

const seed = (now: number) => ({
  runs: seedRuns(now), stages: seedStages(now), checkpoints: seedCheckpoints(now), here: "c3", background: seedBackground(now), schedules: seedSchedules(now),
  remote: true, devices: seedDevices(now), pairing: undefined as Pairing | undefined, link: { state: "online" } as LinkState,
  accounts: seedAccounts(now), slots: 4, roles: seedRoles, legs: seedLegs(now), handoff: handoff(now), verdicts: seedVerdicts(now), version: "第 5 版", rounds: seedRounds(now), attempts: loopAttempts(now), looping: true, review: review(now),
  alerts: seedAlerts(now), quiet: false, failure: seedFailure(now) as FailureData | undefined,
  /** 没提交的改动存下了没有。 */
  saved: false, /** 人是什么时候接过去的。 */ taken: undefined as number | undefined, moving: undefined as SetupStep[] | undefined, place: "copy", setup: undefined as SetupStep[] | undefined,
});

const going: readonly RunAct[] = ["pause", "take-over", "switch", "move", "stop"];
/** 每种处境能做什么。真的宿主自己定。 */
export const phaseActs: Record<Phase, readonly RunAct[]> = {
  "needs-you": ["take-over", "switch", "move", "stop"], failed: ["retry", "take-over", "switch", "archive"], manual: ["give-back", "stop"], running: going, waiting: going, starting: ["stop"], pausing: ["resume", "stop"], moving: [],
  recovering: ["pause", "take-over", "stop"], stopping: [], queued: ["start", "move", "stop"], paused: ["resume", "take-over", "switch", "move", "stop"], limited: ["switch", "move", "stop"], done: ["archive"], stopped: ["retry", "archive"],
};

export type World = ReturnType<typeof seed>;

let count = 0;
const fresh = (kind: string) => `${kind}-${++count}`;
const code = () => Array.from(crypto.getRandomValues(new Uint8Array(6)), (one) => "BCDFGHJKMNPQRTVWXY346789"[one % 24]).join("");
const swap = <T extends { id: string }>(list: readonly T[], id: string, change: (one: T) => T): T[] => list.map((one) => (one.id === id ? change(one) : one));
const without = <T extends { id: string }>(list: readonly T[], ids: readonly string[]): T[] => list.filter((one) => !ids.includes(one.id));

/** 过了一秒。照片每秒走一张，别的运行慢慢来；做完的留一条通知。 */
function onward(was: World, at: number, now: number): World {
  const done: AlertData[] = [];
  const runs = was.runs.map((one): RunData => {
    const { progress } = one;
    if (one.phase !== "running" || !progress || at % (progress.total > 50 ? 1 : 14) !== 0) return one;
    const next = { ...progress, done: Math.min(progress.total, progress.done + 1) };
    if (next.done < progress.total) return { ...one, progress: next };
    done.push({ id: `done-${one.id}-${at}`, kind: "done", title: `${one.title}，做完了`, at: now, from: one.who, source: { id: one.id, name: one.title } });
    return { ...one, progress: next, phase: "done", endedAt: now, now: undefined, background: undefined, unread: true };
  });
  const background = was.background.map((one): BackgroundItem => {
    if (one.phase !== "running") return one;
    if (one.id === "server" && at % 6 === 0) return { ...one, tail: [...one.tail!.slice(-40), `${toWall(now, "Asia/Shanghai").slice(11)} 更新 页面/报名.html`], load: { ...one.load, cpu: 0.03 + (at % 5) / 50 } };
    if (!one.progress || at % 3 !== 0) return one;
    const progress = { ...one.progress, done: one.progress.done + 1 }, tail = one.id === "tiles" ? [...one.tail!.slice(-40), `第 ${progress.done} 块，共 40 块`] : one.tail;
    return progress.done >= progress.total ? { ...one, tail, progress, phase: "done", endedAt: now, exitCode: 0, unread: true } : { ...one, tail, progress };
  });
  let { link } = was;
  if (link.state === "retrying" && Number(link.nextAt) <= now) {
    const attempt = (link.attempt ?? 1) + 1;
    link = attempt > 3 ? { ...link, state: "offline", nextAt: undefined, error: "试了三次都没有回应" } : { ...link, attempt, nextAt: now + attempt * 8_000 };
  }
  return { ...was, runs, background, link, alerts: done.length ? [...done, ...was.alerts] : was.alerts };
}

export function useHost(trouble: boolean) {
  const [world, setWorld] = useState<World>(() => seed(Date.now()));
  const timers = useRef(new Set<number>()), bad = useRef(trouble), latest = useRef(world);
  useEffect(() => { bad.current = trouble; latest.current = world; });
  useEffect(() => { const all = timers.current; return () => { all.forEach((one) => clearTimeout(one)); all.clear(); }; }, []);

  const actions = useMemo(() => {
    const change = (next: (was: World) => Partial<World>) => setWorld((was) => ({ ...was, ...next(was) }));
    const later = (ms: number, act: () => void) => { const id = window.setTimeout(() => { timers.current.delete(id); act(); }, ms); timers.current.add(id); };
    /** 一切操作都从这里走：过一会儿有结果；打开“让操作都失败”时说清楚没成。 */
    const ask = (ms: number, then?: () => void) => new Promise<void>((resolve, reject) => later(ms, () => {
      if (bad.current) return reject(new Error("没连上，什么都没有改。再试一次"));
      then?.();
      resolve();
    }));
    const run = (id: string, next: Partial<RunData> | ((one: RunData) => Partial<RunData>)) => change((was) => ({ runs: swap(was.runs, id, (one) => ({ ...one, ...(typeof next === "function" ? next(one) : next) })) }));
    /** 只有还停在原来的处境，才往下走一步。 */
    const follow = (id: string, from: Phase, next: Partial<RunData>) => run(id, (one) => (one.phase === from ? next : {}));
    const go = { hold: undefined, error: undefined, unread: false } satisfies Partial<RunData>;
    const read = (source: string) => change((was) => ({ alerts: was.alerts.map((one) => (one.source?.id === source ? { ...one, read: true } : one)) }));
    const item = (id: string, next: Partial<BackgroundItem>) => change((was) => ({ background: swap(was.background, id, (one) => ({ ...one, ...next })) }));
    const begin = (id: string) => {
      run(id, { ...go, phase: "starting", startedAt: Date.now(), endedAt: undefined, now: undefined });
      later(1600, () => follow(id, "starting", { phase: "running", now: "正在看上次做到哪里" }));
    };
    const steps = (put: (steps: SetupStep[]) => void, from: number, failAt?: number) => new Promise<void>((resolve, reject) => {
      const next = (at: number) => {
        if (at === failAt) {
          put(setupSteps(at).map((one, own) => (own === at ? { ...one, state: "failed", description: "下载到一半断开了", output: ["正在取 3 个程序", "第 2 个：连接断开", "已重试 2 次"] } : one)));
          return reject(new Error("装程序时断开了"));
        }
        put(setupSteps(at));
        if (at >= 4) return resolve();
        later(750, () => next(at + 1));
      };
      next(from);
    });
    let tripped = false;

    return {
      change, later, ask, read,

      start: (id: string) => ask(400, () => begin(id)),
      retry: (id: string) => ask(400, () => { begin(id); if (id === "photos") change(() => ({ failure: undefined })); read(id); }),
      pause: (id: string, when: "step" | "now") => ask(300, () => {
        run(id, () => ({ phase: when === "now" ? "paused" : "pausing" }));
        if (when === "step") later(3200, () => follow(id, "pausing", { phase: "paused" }));
      }),
      resume: (id: string) => ask(400, () => run(id, { ...go, phase: "running" })),
      stop: (id: string) => ask(300, () => {
        run(id, (one) => ({ ...go, phase: isLive(one.phase) ? "stopping" : "stopped" }));
        later(1400, () => follow(id, "stopping", { phase: "stopped", endedAt: Date.now(), now: undefined }));
        change((was) => ({ background: was.background.map((one) => (one.run === id && !one.endedAt ? { ...one, phase: "stopped", endedAt: Date.now() } : one)) }));
      }),
      takeOver: (id: string) => ask(600, () => { run(id, { ...go, phase: "manual", now: undefined }); change(() => ({ taken: Date.now() })); read(id); }),
      giveBack: (id: string, draft: GiveBackDraft) => ask(900, () => run(id, { ...go, phase: draft.next === "wait" ? "paused" : "running", now: draft.next === "check" ? "正在核对你做的那一步" : "接着往下做" })),
      switchTo: (id: string, request: SwitchRequest) => ask(1100, () => {
        const who = team.find((one) => one.id === request.to)!;
        run(id, { ...go, who, phase: "running", now: "正在读交过来的材料" });
        read(id);
        if (id === "photos") change(() => ({ failure: undefined }));
      }),
      fix: () => ask(700, () => change(() => ({ saved: true }))),
      move: async (id: string, request: MoveRequest) => {
        const was = latest.current.runs.find((one) => one.id === id)!;
        run(id, { phase: "moving" });
        try {
          await steps((moving) => change(() => ({ moving })), 0, bad.current ? 2 : undefined);
          run(id, { ...go, phase: request.goOn ? "running" : "paused", place: placeOf(request.place) });
        } catch (error) {
          run(id, { phase: was.phase });
          throw error;
        } finally { later(600, () => change(() => ({ moving: undefined }))); }
      },
      archive: (ids: readonly string[]) => change((was) => ({ runs: without(was.runs, ids) })),
      restore: (runs: readonly RunData[]) => change(() => ({ runs: [...runs] })),
      rename: (id: string, title: string) => ask(500, () => run(id, { title })),
      rewind: (id: string, _scope: RewindScope) => ask(800, () => change((was) => {
        const at = was.checkpoints.findIndex((one) => one.id === id), to = was.checkpoints[at]!;
        return { here: id, checkpoints: [...was.checkpoints, { id: fresh("point"), title: `退回之前（${to.title}之后）`, at: Date.now(), changes: { files: 0, added: 0, removed: 0 }, kept: true }] };
      })),
      keep: (id: string, kept: boolean) => ask(250, () => change((was) => ({ checkpoints: swap(was.checkpoints, id, (one) => ({ ...one, kept })) }))),

      stopItem: (id: string) => ask(300, () => { item(id, { phase: "stopping" }); later(900, () => item(id, { phase: "stopped", endedAt: Date.now() })); }),
      restartItem: (id: string) => ask(400, () => {
        item(id, { phase: "starting", startedAt: Date.now(), endedAt: undefined, exitCode: undefined, error: undefined, unread: false });
        later(1500, () => item(id, id === "tests" ? { phase: "done", endedAt: Date.now(), exitCode: 0, tail: ["✓ 座机号不能当手机号", "", "38 过，用了 40 秒"] } : { phase: "running" }));
      }),
      dismissItem: (id: string) => change((was) => ({ background: without(was.background, [id]) })),
      stopAll: () => ask(700, () => change((was) => ({ background: was.background.map((one) => (one.endedAt ? one : { ...one, phase: "stopped", endedAt: Date.now() })) }))),
      clearItems: () => change((was) => ({ background: was.background.filter((one) => !one.endedAt) })),

      toggleSchedule: (id: string, on: boolean) => ask(350, () => change((was) => ({ schedules: swap(was.schedules, id, (one) => ({ ...one, on })) }))),
      runSchedule: (id: string) => ask(400, () => {
        const outcome = fresh("outcome"), at = Date.now();
        change((was) => ({ schedules: swap(was.schedules, id, (one) => ({ ...one, running: true, outcomes: [...(one.outcomes ?? []), { id: outcome, at, state: "running" }] })) }));
        later(5000, () => change((was) => ({ schedules: swap(was.schedules, id, (one) => ({ ...one, running: false, outcomes: swap(one.outcomes ?? [], outcome, (own) => ({ ...own, state: "done", took: 5000, text: "手动跑的一次" })) })) })));
      }),
      copySchedule: (id: string) => ask(300, () => change((was) => { const at = was.schedules.findIndex((one) => one.id === id), one = was.schedules[at]!; return { schedules: was.schedules.toSpliced(at + 1, 0, { ...one, id: fresh("schedule"), title: `${one.title}（副本）`, on: false, running: false, outcomes: [] }) }; })),
      deleteSchedule: (id: string) => ask(400, () => change((was) => ({ schedules: without(was.schedules, [id]) }))),
      saveSchedule: (id: string | undefined, { who, place, ...draft }: ScheduleDraft) => ask(700, () => change((was) => {
        const next = { ...draft, who: team.find((one) => one.id === who), place: place ? placeOf(place) : undefined };
        return { schedules: id ? swap(was.schedules, id, (one) => ({ ...one, ...next })) : [{ id: fresh("schedule"), on: true, ...next }, ...was.schedules] };
      })),

      toggleRemote: (on: boolean) => ask(500, () => change((was) => ({ remote: on, pairing: undefined, devices: was.devices.map((one) => (one.own || on ? one : { ...one, state: "offline", seenAt: Date.now() })) }))),
      pair: () => ask(400, () => {
        const pairing: Pairing = { code: code(), link: "https://example.invalid/pair", expiresAt: Date.now() + 120_000 };
        change(() => ({ pairing }));
        // 演一下：过一阵，有一台新设备输入了这个码。
        later(14_000, () => change((was) => (was.pairing?.code !== pairing.code ? {} : { pairing: undefined, devices: [...was.devices, { id: fresh("device"), name: "新加的手机", kind: "phone", reach: "view", state: "idle", description: "刚刚连上" }] })));
      }),
      reach: (id: string, reach: RemoteDevice["reach"]) => ask(300, () => change((was) => ({ devices: swap(was.devices, id, (one) => ({ ...one, reach })) }))),
      forget: (id: string) => ask(400, () => change((was) => ({ devices: without(was.devices, [id]) }))),
      drop: () => change(() => ({ link: { state: "retrying", attempt: 1, nextAt: Date.now() + 9_000, queued: 2, since: Date.now() } })),
      reconnect: () => { change((was) => ({ link: { ...was.link, state: "connecting", nextAt: undefined } })); return ask(1300, () => change(() => ({ link: { state: "online" } }))).catch((error: unknown) => { change((was) => ({ link: { ...was.link, state: "offline", error: "那台电脑没有回应，可能睡着了" } })); throw error; }); },
      local: () => change(() => ({ link: { state: "online" } })),

      refresh: (id: string) => ask(900, () => change((was) => ({ accounts: swap(was.accounts, id, (one) => ({ ...one, state: "ok", checkedAt: Date.now(), windows: one.windows.map((window) => (window.used === undefined ? { ...window, used: 0.31 } : window)) })) }))),
      extra: (id: string, on: boolean) => ask(500, () => change((was) => ({ accounts: swap(was.accounts, id, (one) => ({ ...one, extra: { ...one.extra, on } })) }))),
      setSlots: (slots: number) => ask(300, () => change(() => ({ slots }))),

      choosePlace: (place: string) => {
        change(() => ({ place, setup: undefined }));
        if (place !== "box") return;
        const fail = tripped ? undefined : 2;
        tripped = true;
        void steps((setup) => change((was) => (was.place === "box" ? { setup } : {})), 0, fail).catch(() => {});
      },
      resumeSetup: () => steps((setup) => change((was) => (was.place === "box" ? { setup } : {})), 2),
      skipSetup: () => steps((setup) => change((was) => (was.place === "box" ? { setup: setup.map((one, at) => (at === 2 ? { ...one, state: "skipped" } : one)) } : {})), 3),

      setRoles: (roles: CrewRole[]) => ask(500, () => change(() => ({ roles: roles.map((role) => ({ ...role, now: undefined })) }))),
      askReview: (id: string) => ask(300, () => {
        change((was) => ({ verdicts: swap(was.verdicts, id, (one) => ({ ...one, state: "running", open: undefined, text: undefined, version: was.version })) }));
        later(3600, () => change((was) => ({ verdicts: swap(was.verdicts, id, (one) => ({ ...one, state: "passed", at: Date.now(), text: "这一版没有问题" })) })));
      }),
      waive: (id: string, reason: string) => ask(400, () => change((was) => ({ verdicts: swap(was.verdicts, id, (one) => ({ ...one, state: "waived", text: reason, at: Date.now() })) }))),
      finding: (id: string, act: string, note?: string) => ask(500, () => change((was) => ({ review: { ...was.review, findings: was.review.findings.map((one) => (one.id !== id ? one : { ...one, state: act === "dismiss" ? "dismissed" : act === "reopen" ? "open" : "fixed", ...(note ? { reply: note } : {}) } as typeof one)) } }))),
      unloop: (choice: string) => ask(700, () => { change(() => ({ looping: false })); run("form", { phase: choice === "ask" ? "paused" : "running", now: choice === "ask" ? undefined : "换了一条路：在保存之前检查" }); }),

      recover: (option: string) => ask(800, () => {
        change(() => ({ failure: undefined }));
        run("photos", (one) => ({ ...go, phase: "recovering", endedAt: undefined, now: "正在接回第 188 张", ...(option === "other" ? { who: team[1]! } : {}), ...(option === "again" ? { progress: { done: 0, total: 312 } } : {}) } satisfies Partial<typeof one>));
        later(2600, () => follow("photos", "recovering", { phase: "running", now: "正在分“摊位”和“人像”" }));
        read("photos");
      }),
      retryNow: () => ask(1200, () => change((was) => (was.failure ? { failure: { ...was.failure, retryAt: Date.now() + 180_000, retries: { done: Math.min(5, (was.failure.retries?.done ?? 0) + 1), total: 5 }, attempts: [...(was.failure.attempts ?? []), { id: fresh("try"), at: Date.now(), text: "再读一次第 188 张", result: "failed", description: "还是断在同一张" }] } } : {}))),
      holdRetry: () => change((was) => (was.failure ? { failure: { ...was.failure, retryAt: undefined } } : {})),

      readAlerts: (ids: readonly string[], seen: boolean) => change((was) => ({ alerts: was.alerts.map((one) => (ids.includes(one.id) ? { ...one, read: seen } : one)) })),
      snooze: (id: string, minutes: number) => change((was) => ({ alerts: swap(was.alerts, id, (one) => ({ ...one, snoozedUntil: Date.now() + minutes * 60_000 })) })),
      removeAlerts: (ids: readonly string[]) => change((was) => ({ alerts: without(was.alerts, ids) })),
      mute: (source: string) => ask(300, () => change((was) => ({ alerts: was.alerts.filter((one) => one.source?.id !== source) }))),
      setQuiet: (quiet: boolean) => ask(200, () => change(() => ({ quiet }))),
      answer: (time: string) => ask(500, () => { run("notice", { ...go, phase: "running", now: `按 ${time} 改两份通知` }); read("notice"); }),
      clear: () => change(() => ({ runs: [], background: [], schedules: [], alerts: [], legs: [], verdicts: [], rounds: [], looping: false, failure: undefined, link: { state: "online" } })),
      reset: () => setWorld(seed(Date.now())),
    };
  }, []);

  // 世界自己也在往前走：进度、输出、断线后的重连。
  const beat = useRef(0);
  useEffect(() => {
    const id = window.setInterval(() => {
      if (document.hidden) return;
      const at = ++beat.current, now = Date.now();
      setWorld((was) => onward(was, at, now));
    }, 1000);
    return () => clearInterval(id);
  }, []);

  return { world, ...actions };
}

export type Host = ReturnType<typeof useHost>;
