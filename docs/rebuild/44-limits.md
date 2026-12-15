# 44: continuing work at a provider limit (D30)

Design 65, settled by two designers, divides [the runtime's](41-runtime.md) slice 10 into three.
The person's policy decides whether work continues, waits or stops. A waiting session shows
when it will try again and wakes itself once. The person can always stop it.

## Which account runs

Only `settings/machine.json` declares accounts. Each provider has its own ordered list of names
and environments. An account has its own home on that machine. Signing in belongs to the provider.
The runtime holds no credentials.

```json
{
  "version": 1,
  "accounts": {
    "claude": [
      { "name": "day", "env": { "CLAUDE_CONFIG_DIR": "/homes/day" } },
      { "name": "night", "env": { "CLAUDE_CONFIG_DIR": "/homes/night" }, "enabled": true }
    ]
  },
  "defaults": { "cast": { "provider": "claude" } },
  "roles": {
    "builder": {
      "cast": { "next": [{ "provider": "second", "model": "large" }] },
      "onLimit": ["account", "agent", "wait"]
    }
  }
}
```

The runtime sends the requested cast and an optional `except` list of account names to
`config.session.prepare@1` and `config.explain@1`. A requested cast replaces the role's whole choice of provider, model,
effort and account. [Configuration](39-configuration.md) resolves that choice before opening the
attempt's consumer. It walks the provider's list in the person's order, skipping disabled accounts
and those in `except`. Enabled defaults to true. A cast naming an account pins it. Automatic
selection on that provider can use only that account. A `cast.next` entry on the same provider
inherits the pin if it omits the account. A conflicting pin rules the entry out.
With no eligible choice prepare refuses with “no account ready”.
With no accounts declared for the provider and no pin the driver keeps its usual home.

A reload keeps the live attempt's whole cast (provider, model, effort and account), pin status
and account environment, even if the account changes, moves down the list, becomes disabled or
disappears. A resend returns that same choice. Only a new attempt takes an edited cast and
walks the edited list.

Configuration stamps `provider` and, where selected, `account` on the same consumer. An account
is an attribute. The kernel interprets neither field. The given carries the selected cast and
distinguishes a pin from an automatic choice. Account variables override ordinary settings by
name, ignoring case as the launch environment does. For [Claude](42-claude-driver.md) this makes
the launch and transcript lookup use the same `CLAUDE_CONFIG_DIR`. The run records its
effective cast and `turn.ran` still records the driver's evidence of what ran.

Configuration resolves helper and summary casts too. On the attempt's provider they start on
its account and home even when the model or effort changes. Naming that account pins it for the
helper. Configuration refuses a different account on that provider at start. A helper inherits
its parent's `onLimit` at start. It can later move without changing its parent's account.
On a different provider a cast may pin one of that provider's accounts. Configuration walks
that provider's list, honours the pin if present and
applies the selected account's environment over ordinary settings.

## What to do at a limit

`onLimit` and `cast.next` each resolve as one key in defaults and role blocks, in the usual scope
order. A narrower list replaces a wider list whole. Both lists travel with the given, count in
`GivenHash` and appear with their origins in explain. Neither changes the permission profile.
The default is `["account", "agent", "wait"]`. Settings reject an empty `onLimit`. Try the steps
in order and take the first that can act. If none can, stop for the person to resume. This includes
`["account"]` with no ready account and `["agent"]` with no `cast.next`.

| Step | Action |
|---|---|
| `account` | Choose a ready account of this provider, respecting a pin. |
| `agent` | Walk `cast.next` in order, skipping entries without a suitable driver or usable model window. Each entry is a whole cast with its own provider. Only listing a cast permits an automatic change of agent or model. |
| `wait` | Hold the session and wake it at the earliest available reset, or probe when unknown. |
| `stop` | Stop a top-level session for the person to resume. A helper returns `limited` as a failure. |

`session.start` can replace the list with its own `onLimit` attribute, a nonempty list of step
names. `session.requested` records the override for replay. A person can send `session.limit`
with the same attribute until the wait accepts a reset or message, even if the old run takes
longer to close. The runtime records `session.limit.changed` and applies
the new order immediately. If the session still waits, the same commit records a new wait and
arms its wake. Compare permitted destinations with the current account's own reset or probe,
measured from the limited end. A move or replacement wait wakes a paused reader.

## Hold and wake once

Keep `account.limited` on the turn with the open run's provider and whether it is a summary.
A missing account takes the run's cast account. A limited summary counts against the summary
account and fails the summary. Reopen work immediately with the original entries and queued input.
Skip further summaries on that cast until the summary limit clears or reaches its next probe or reset.
Decide at the turn's `limited` end, after stop and hand-back have had precedence.
A provider exiting just after the limit is an expected close. It spends no death retry. If a wake
is ready while the limited run is still resident, close that run and wait for its exit before
starting the wake on a new run. While waiting, keep and renew the take of a question so the
work turn can answer the same request.
While the limit stands only the matching reset or a person's message can start a turn. A person's
message during the wait means “continue now”. Its turn may answer the held question. Other inputs
wait.

The account fold counts consecutive limits and failed probes per provider, account and reported
family across moves and restarts. When the policy reaches `wait`, commit the limited turn end,
`session.waiting { reason, account, family?, until?, probe, attempt, next }`
and a due `work.reset` about the consumer in [one unit](43-once.md). The reason is `limit`.
For a known reset, `until` is the provider's time. Allow five seconds for clock skew. If that
due time has already passed, treat the reset as unknown. For an unknown reset omit `until`,
set `probe` and schedule the first probe 15 minutes from now. Double the delay up to four hours
only when a scheduled probe itself hits the same limit, including a probe on another account
chosen for the wake. Manual attempts and known resets leave
the probe count alone. From the second consecutive limit in that scope, set `next` no earlier
than the current probe delay from now, even for a known reset. The wake itself is one real turn.

Guard the reset body `{ run, turn, text }` as for parking. Only the outstanding wait for that run
and turn with the recorded due time accepts `continue` as a reset entry. A late or repeated wake is inert. The
kernel's open ends the old consumer's timers. Recovery prepares a listening attempt even
without queues and re-arms the wait in the new consumer's opening unit at the recorded `next`.
Once a reset or message is waiting for admission, recovery already has its input and sends
no replacement timer. Withdrawal clears the question's take. If the limited turn was answering
that question, withdrawal ends an unspent wait. A wake already accepted for admission still runs.
The limited run must still close before the next turn. Once parked, a session with no more
work, wait or queues releases the consumer the wait kept.

## Moving and measuring (10c)

Only a committed `limited` end spends an account, once per turn even with several reports.
Only an uninterrupted yield with evidence that the turn ran clears the account-wide limit
and the limit for the run's model family.
Only the `account` and `agent` steps of `onLimit` exclude spent accounts when checking a
candidate's provider and model with explain. Ordinary starts, retries and recovery send no
exclusions. Configuration keeps no usage state. Skip a candidate if its window cannot fit the
pinned entries and the continuation, explain fails or no account is eligible.
When all are spent, a wait uses the earliest reset among the choices the policy tried.
If another cast resets first, the wait keeps it in `onReset` and accepting the timer commits
the move with the reset entry.

An immediate move commits `session.moved { from, to, why }` with the limited end or policy
change, the starting state and one `continue` entry. The reason is `account` or `agent`.
The move keeps the pin status and exclusions for prepare. Close the run before preparing
attempt n+1. The work run opens cold from the same entries. A restart between these steps
uses the recorded destination and pending input, without choosing or moving again. Recovery
of a wait keeps its work cast until the wake. Recover a helper on its own last work cast with
its recorded pin status, even if its parent changed accounts. For prepare and the helper's explain, `selection=automatic` on
a named account distinguishes a recorded automatic choice from a person's pin. A reorder
cannot redirect a committed move. A disabled or missing account still fails prepare.

The next attempt keeps the session's live consumer. Configuration re-stamps `provider` and
`account` with the same attribute replacement it uses on reload. Releasing the consumer would
interrupt its started takes and end its helpers. Keeping it leaves the receipt and renewal in
place, so no live handover or change to `kernel.take.resume` is needed. After a kernel restart
the new consumer resumes the held take as usual.

The runtime folds its own facts at commit and on replay. Across sessions, `RuntimeService.Accounts`
joins `turn.usage` to the run's cast by provider and account, including a provider's unnamed home.
Each reading replaces the previous totals for that turn. A quota report becomes `account.usage@1`
and supplies the latest reading beside the totals. Sessions submit their writes independently.
The fold uses commit sequences to order usage per session, quota per account and limits and
clears per scope. There is no poll.

The account's `limitedUntil` is the reset or, when unknown, the next probe. A limited end records
its time so replay computes the same delay. A named family has its own reset, shared by models
reported in that family. The fold associates the run's model with the reported family. A limit
without a family applies to every model. A quota warning alone excludes nothing.

In layer 6 the window reads `account.limited`, `session.waiting`, `session.moved`, `account.usage`
and `turn.ran`. Show the wait, its next wake and what ran. Offer a message to continue now, stop,
`session.limit` and settings by scope.

## Borrowed and rejected

From [Orca's accounts and switching](../entries/orca-index.md#accounts-sign-in-limits-and-switching)
take one home per account and a walk in the person's order that skips spent accounts until reset.
Keep the link between a continuation and the turn that hit the limit. A bus timer replaces
Orca's periodic sweep because it can commit with the wait and name the exact consumer.
Reject opt-in account switching because the person asked that work continue. Reject history shared by
junction because the entries already hold the conversation. A successor session would give a
second way to hand off work that a new attempt can carry. Ranking by headroom would change the
person's order. Set aside a non-generating usage read for unknown resets until a capture proves
the driver can read usage.

## Slices

- **10a.** Accounts in the cast, prepare with the requested cast and exclusions, a pin, scoped
  `onLimit` and `cast.next`, and proof of the home at launch.
- **10b.** The limit fold, hold and wait, session policy overrides, recovery and probes.
- **10c.** Moves to the next account or listed agent and the usage fold.

Only the rebuild's current record shape is read (D2). Older builds over a purged store are unsupported.
