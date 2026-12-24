# 44: continuing work at a provider limit (D30)

The person's policy decides whether [a session](41-runtime.md) continues, waits or stops
at a provider limit. A waiting session shows when it will try again. The person can send a
message to continue now, change the policy or stop. [Note 43](43-once.md#a-limit-across-a-crash)
gives the commit boundaries for each choice and its recovery.

## Which account runs

Only `settings/machine.json` declares accounts. Each provider has its own ordered list of names
and environments. The driver declares whether it signs in and whether it keeps a login in a directory.
An account without a directory is known by provider and account name.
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

[Configuration](39-configuration.md) resolves the cast in `Profile.cs`. A requested cast
replaces the role's whole choice of provider, model, effort and account. Prepare, explain and
Roles use `AccountSettings.Eligible` to honour pins and skip disabled accounts. Prepare and
explain also exclude names in `except`. A driver reading can rule out an account
that needs sign-in or lacks the requested model. An unchecked home leaves the explicit
model for the driver to check. Interrupted discovery after sign-in requires a refresh.
Take the eligible account with the fewest live
sessions. The provider's configured order breaks ties. Enabled
defaults to true. Naming an account pins it. No eligible choice gives the reason or “no account ready”.
With no list and no pin the driver uses its own defaults. [A driver without sign-in](73-ports.md)
can serve a named account directly. Discovery can also run without an account directory. Removing the last account leaves an
empty list, so even an automatic cast has no eligible account.

The runtime's [session table](../../src/Daoris.Runtime/SessionTable.cs) folds the resolved
work cast from `session.opened` and the destination from `session.moved`. Each other
active session counts once, including helpers, queued, parked and waiting sessions.
A summary keeps the work assignment. Stopping releases it. Reopening to settle a door
on recovery leaves a stopped session out of the counts until it resumes.
[Preparation](../../src/Daoris.Runtime/Preparation.cs) serializes starts, resumes and
moves through the choice and reservation. Each choice gets one runtime lease starting
when it acquires the semaphore. Retrying a prepare keeps its original deadline. The table counts the
reserved destination in place of the departing account until the opening or move
commits. A failed choice or commit releases the reservation.
The runtime sends these counts by provider and account in prepare and explain. A caller
without a snapshot gets configured order.

The given distinguishes a pin from automatic selection. Configuration stamps `provider` and
any `account` on the consumer. The kernel treats both as attributes. Account variables
override ordinary settings by the system's variable name comparison. For [Claude](42-claude-driver.md) this
keeps launch and transcript lookup on the same `CLAUDE_CONFIG_DIR`. Reload and resend keep
the live attempt's cast, pin status and account environment even if its account disappears.
A fresh attempt can take edited settings.

`RuntimeService.ForRunAsync` in the runtime's `Preparation.cs` binds a helper or summary. On the
attempt's provider it keeps that account and home, even across a model or effort change.
An explicit matching account pins it. A conflicting account is refused. On another provider
explain uses that provider's counts and honours any pin. A helper inherits its parent's
`onLimit` at start and can later move independently.

## What to do at a limit

`onLimit` and `cast.next` resolve as separate keys in defaults and role blocks. A narrower
list replaces a wider one whole. Both travel in the given, count in `GivenHash` and appear
with origins in explain. Neither changes the permission profile. `onLimit` must be nonempty.
Its default is `["account", "agent", "wait"]`. `session.start` can supply a replacement in
the `onLimit` attribute. `session.requested` preserves it for replay.

At a limited work turn end, try steps in order until one can act. Exhausting the list stops
the session. Only listing a cast permits an automatic change of agent or model.

| Step | Action |
|---|---|
| `account` | Look for a ready account on the current provider, respecting a pin |
| `agent` | Try whole casts in `cast.next` order. On the pinned provider inherit an omitted account and skip a conflicting one |
| `wait` | Use the earliest permitted wake found so far, including the current account's own reset or probe |
| `stop` | Leave a top-level session resumable or return a helper failure with reason `limited` |

`LimitPolicy.cs` supplies driver cards and explain replies to the pure `MovePlan.Choose`
in [Moves.cs](../../src/Daoris.Runtime/Moves.cs), and what is known of [the models on an account](192-model-window.md).
A cast is measured as it stands and again once explain has named its account. One too small there is asked for again without that account.
Skip a missing driver, unusable model, window too small for the pins and continuation,
refused explain or ineligible account. For each candidate, try now and consider any earlier
future resets if necessary. The first ready choice beats a future one. `Input.LimitDecided`
carries the cause and choice to `Limits.cs` for the transition.

A `session.limit` request replaces the order immediately and records `session.limit.changed`.
Compare against the current account's time measured from the original end. A move or
replacement wait wakes a paused reader. Once the wait has accepted a message or reset, even
if the run is still closing, the refusal says “its wait already accepted a wake”. With no
wait it says “it is not waiting at a limit”.

## Moving and measuring

`run.opened` carries the prepared account's `accountId`, a fingerprint of the effective home
and the identity the provider reported, if known, and of [its site](102-execution.md) if it has one. A wait keeps the fingerprint of the account
it probes. Replay, live usage and clears follow this key within the provider. A new name
for the same home and identity keeps its allowance. Reusing a name for another home or login
cannot transfer it. Resolve each candidate's current name before sending exclusions to Configuration.

`SessionTable.cs` orders each provider and account's limits and clears by commit sequence across
sessions, including a provider's unnamed home. `account.limited` takes the run's provider,
whether it is a summary, and the reported account or the run's account. Only a committed
`limited` end spends the account, once even after several reports. Only an uninterrupted
yield with evidence that the turn ran clears the observed provider and account. When the
driver omits the account, the run's cast supplies it. `turn.usage` and `account.usage` remain on
the bus. Quota warnings alone exclude nothing.

Automatic `account` and `agent` choices skip accounts still spent at the time under
consideration. Preparation checks that provider's configured accounts again on start, retry,
recovery, wake and move. An automatic choice can leave a spent account for a ready one. It passes over an account
the same cast just failed on, as a move does, unless the work has gone back to it.
A pin keeps its account. With none ready, an ordinary new start tries its role's permitted
alternatives, then waits for the earliest usable reset or stops as configured. This consumes
no run. A message can wake the session early. The first turn still carries the original request
and any new message follows it, even after a policy change or a move to another provider.
An explicit resume, an existing probe, a committed move or a reopen to settle outstanding
work can still attempt the chosen account. A limited summary charges
its own account. Keep the entries and queued input and try work. Skip further summaries on
that account until its summary limit clears or its next probe or reset arrives.

`LimitState` on the session keeps the pending report, turn history, override, wait and
destination. A move records `from`, `to`, the reason (`account` or `agent`), pin status
and exclusions, and whether the person (`byPerson`) or the agent through `hand_over` (`byAgent`,
[note 41](41-runtime.md)) asked for it; a move at a limit has neither. The person can [name the cast](194-directed-move.md). A cast that failed rather than ran out leaves by the
same choice, with the reason in `failed` ([note 41](41-runtime.md#failures)). Close the old run, then prepare the next attempt and open cold from the
same entries. `Preparation.cs` reuses the live consumer so its children and calls survive.
Configuration replaces its provider and account attributes.

A recorded destination stays fixed across a reorder. `selection=automatic` on a named
account preserves an automatic choice without pinning it. A disabled or missing account
still fails prepare. A recovering waiter keeps its work cast until the wake. A helper
recovers its own last work cast and pin status even if its parent has moved.

## Hold and wake once

`session.waiting` records the reason `limit`, account, attempt count, any provider reset
`until`, whether this is a `probe` and the actual wake time `next`. If another eligible
cast resets first, `onReset` holds the move to make when the wait accepts a reset.

[`LimitRetry`](../../src/Packages/Daoris.Accounts/LimitRetry.cs) supplies the runtime and the window with the same
timing constants. The limited end records its time so replay computes the same delay.

- For a known reset, allow **5 seconds** for skew. If that time has passed, treat it as unknown.
- For an unknown reset omit `until` and probe after **15 minutes**. A scheduled probe that
  hits the same provider and account again doubles the delay up to **4 hours**. This includes
  a probe on the destination account. Manual attempts and known resets leave the count alone.
- From the second consecutive limit in that scope, wait at least the current probe delay
  from the limited end, even with a known reset. `LimitedUntil` exposes the provider reset
  or the next probe. The wake runs a real turn.

Each wait keeps its own durable `work.reset` timer. It must name the session, run, turn
and recorded due time and carry `continue`. `LimitState.ProbeScope` captures the provider
and account when the wait is recorded, including an unnamed home or the destination of an
`onReset` move. Reset decisions for that scope run one at a time through commit. The
first committed reset entry claims the probe. Other timers on that account are acknowledged
without starting turns. A failed write leaves the next timer free to try. A timer the session gets to
only after its lease [still counts, once](43-once.md#one-step-one-unit).

The [session table](../../src/Daoris.Runtime/SessionTable.cs) folds each probe and answer
and decides whom to wake. The work turn must run on the waiting provider and account.
A confirmed uninterrupted yield on that scope wakes the idle waiters, including those
with a later timer. Another limit on that scope gives them the same new delay. Each keeps
its own destination. A limit on that scope committed after the wait by a session that was
not probing also counts. Even after a successful probe, a more recent limit still in force
at wake time delays the turn. A waiter with an open door takes the committed answer as soon as
it becomes idle. It also rechecks an overdue wait then, even if the previous probe
stopped, failed or ran on a different scope and supplied no answer.
A summary cannot answer a work probe.

Each inbox checks that the same wait still stands. The shared reset entry or replacement
wait links to the answering turn end in `Re`. Replay can therefore distinguish a shared
wake from a probe and apply an answer newer than a still-outstanding wait.
A person's message can still wake its session independently. Question answers and
helper outcomes queue. Return offers without replacing a held question. A provider exit
just after the limit spends no death retry. If the run is still resident, wait for its close
before opening the next run.

Withdrawing the held question ends its unspent wait. An accepted wake still runs. A parked
session without work, waits or queues can release the consumer the wait kept.

## Borrowed and rejected

From [Orca's accounts and switching](../entries/orca-index.md#accounts-sign-in-limits-and-switching)
take one home per account and skip spent accounts on a move until reset. Use the person's
order to break ties in live session count.
Keep the link between a continuation and the turn that hit the limit. A bus timer replaces
Orca's periodic sweep because it can commit with the wait and name the exact consumer.
Reject opt-in account switching because the person asked that work continue. Reject history shared by
junction because the entries already hold the conversation. A successor session would give a
second way to hand off work that a new attempt can carry. Live session counts are available
even when the provider reports no headroom. [Account checks](51-surface.md#accounts-and-roles-slice-3)
can read Codex usage outside a turn. A window reading alone never resumes a parked session.

Only the rebuild's current record shape is read (D2). Older builds over a purged store are unsupported.
