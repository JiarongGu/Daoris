# 100 · A plugin is a layer of service

The person (12-22): "其实插件就是插件 因为我们内核上其实可以做拦截。。也就是说插件可以做到拦截 调度接收甚至注册自己
所以可以表现的和HAL 驱动一样 是一层服务", and before that: "插件不一定是 driver 但是插件可以是driver 也可以是hal
你看着设计吧 不要做窄了".

HAL is a service because it holds a [handle](40-bus.md#the-words) and speaks on the bus. The kernel knows nothing
else about it. A plugin gets the same handle, so it is the same kind of layer. It needs no display. One plugin can bring
several parts, and being a driver or a platform is only one thing a part can be.

The [Daybook service](../../examples/extensions/Daoris.Example.Daybook/Daybook.cs) intercepts a start,
follows completed sessions, answers requests and schedules a write through the HAL.
Its tests run the service on the kernel with a platform. The [Journal example](144-extension-consumers.md)
adds a panel to the same kind of service. Both build against the public packages.

## Two ways in

- **At the start**, a public class implements [`IExtension<T>`](../../src/Daoris.Extension/Extension.cs) for a contract
  the system is assembled from: the platform, or the list of drivers, package formats, services or displays. It returns
  what stands next: one more, a wrapper around what is there, or a replacement. It may do so for several contracts.
  A folder can also hold a description in place of code. A reader the build brings (`IDescription`) then makes its parts.
  [An ACP program](120-acp-programs.md) comes in this way.
- **While it runs**, a service ([`IService`](../../src/Daoris.Extension.Services/IService.cs)) has its handle. What it does there it names with message kinds of its own, so
  there is no list of plugin categories to extend. `Handle.OpenAsync` opens a further consumer under it, with its own
  groups, takes, rules and calls. It may send the kinds named, as far as its opener may. It ends with its handle, or with
  its opener's.

An installed plugin's code runs in its own time at the start too. It has 30 seconds to load and 30 for each turn. One that
takes longer is left out and named as failed. If it extends the platform the start ends and says so, as for any failure there.

There is one bus and one registration. The [charter](39-configuration.md#rules-and-the-charter) holds the services, and
groups are the only subscriptions.

## Four things a service does on the bus

| | How | When it sees a message | What it can do to it |
|---|---|---|---|
| Follow | a watching group | once admitted | nothing: no one waits for it |
| Receive and schedule | a taking group | once admitted, one take at a time | answer, give back for later, limit how many run at once |
| Register | `IExtension<T>`, `Handle.OpenAsync` | | add a layer, or a reader and sender of its own |
| Intercept | `Handle.InterceptAsync` | after the gate allows it, before anyone can read it | let it on, change it, refuse it, answer it, hold it |

Following is not interception. A watch reads what was admitted, when others may have acted on it already.

## Interception

An intercepting group is the third kind of group. It gets every request, and every call, of its kinds. Those are the
messages somebody waits on. A plain send tells what has happened, so it can only be followed. The kernel's own verbs and
messages pass no interceptor.

`Read.Intercepted` marks such a read. Its reader settles it in one of these ways:

- `Acknowledge(receipt)` lets it on as it is.
- `Change(receipt, message)` lets a request on with another subject, attributes, text and body. Its kind stays.
- `Refuse(receipt, reason)` ends it. The sender reads the reason.
- `Acknowledge(receipt, answer)` answers a request in place of the service behind. The answer's sender is the interceptor.
- `GiveBack(receipt, at)` holds it until then.

**Permission.** The gate judges first, so an interceptor never sees what was denied. A changed message is still its
sender's act and is judged again. If the sender may not send it, the change is refused and the interceptor keeps the
message as it was. An approval covers the wording the person saw, so a change drops it and may ask again. Joining is
itself judged. The gate sees `intercepts` and the kinds, so a rule can say who may stand where.

**Order.** Interceptors stand in the order their services are listed in the charter, and a service's own group comes
before those of consumers it opened. Each sees a message once. What an interceptor sends goes on from where it stands.
It can therefore ask the service behind it, and two interceptors cannot answer each other in a circle.

**Record and replay.** A message gets its read position only when it leaves the last interceptor. What the sender wrote
stays. A change is a message of the interceptor's own, linked to the first. Readers, watches and replays see the content
that was admitted. An unfinished interception does not outlive the run, as a held ask does not. Whoever asks for that key again
hears that it ended, and sends the request under a new one.

**Failure.**

- A group stands only while a member is attached. When the last one leaves, or takes nothing for a lease, what it has not
  begun goes on without it.
- A message in hand when its interceptor is lost is refused, with that reason. It may have been about to say no.
- A deadline and a withdrawal work as for any held message. `Read.Ended` tells the interceptor. One that ends while an
  interceptor has it tells its sender which one had not let it on, since the service it was for never saw it.
- The deadline is the sender's, so holding a message does not extend it. An interceptor that wants the work done later
  than that answers in place, saying when, and sends a request of its own at that time.

**Sending again.** A key names one send for good, whatever an interceptor made of it. `Stored.Written` is what the sender
wrote and `Stored.Message` what was admitted. Whoever tells a repeat from another message under the same key compares with
the first. The window does, so a press tried again after an interceptor changed it finds its own result.
- A stream or other live object beside a message goes to its reader, never to an interceptor.

A provider's own act, such as a file edit inside Claude Code, reaches the bus as a call that asks leave. An interceptor
can let it on or refuse it. It cannot change it, because the provider carries out what it wrote.

## What a plugin does now

What a plugin says it can do and what it does are two things. Its `Service` declares the kinds it serves, and
`extension.listed` carries them. What it does is where it stands on the bus, which only the kernel knows.
`Handle.StandingAsync` reads that for every service of the charter in the same way, Hal and the runtime included. It gives
consumer ids and groups, and names no plugin. For each group a service stands in, itself or through a consumer it opened,
it tells the kinds, whether the group follows, takes or intercepts, how many messages the service holds, how many wait, how
many the group was given in this run, and when the last came.

A membership counts only while its handle is attached. A service that left keeps its groups in the record, but it stands
nowhere. The reading comes from memory and writes nothing.

[ExtensionRows](../../src/Daoris.Views/ExtensionRows.cs) matches it by consumer to the services on the list.
Views also reads the plugin service's `State` events and its `Found` replies directly. A package format stays in its driver.
*What they do now* in Settings ([note 109](109-extensions-at-work.md)) then shows for each service:

- what it stands before, takes and follows, with what it has in hand;
- the kinds it declares and takes nowhere now;
- that it is not running, where its handle is gone.

Under a driver it shows how many conversations it has at work, from the conversations' own facts. A platform, a plugin
format and a panel show only that they are in force, since nothing observes their use.

The window looks every two seconds, in the loop that also reads the machine's load, and only while Settings is open. A
look that finds nothing new sends nothing. Leaving Settings drops the reading, so coming back never shows an old one as
current. Whether anyone looks, and whether the plugin's own panel is open, changes nothing of what the plugin does.

## When a service falls

A reading that throws, or ends before Daoris does, is a failure. The
[host](../../src/Daoris.Host/ExtensionService.cs) detaches the service and opens it again as the same consumer with another
handle, after the pause every service here leaves a failing one ([RecordWrites](../../src/Core/Daoris.Kernel/RecordWrites.cs)):
the backoff, doubled each time, up to a minute. It never stops trying. Settings names the failure until the service has
read for as long as the pause before it, and an unchanged list is not told again.

What becomes of the messages is the kernel's to decide, by the rules every reader has:

| The request | What its sender hears |
|---|---|
| begun by the service that fell | `kernel.interrupted` at once. It is never handed out again, since part of it may have happened |
| taken but not begun, or not taken yet | nothing yet: the next opening takes it, up to the deadline the sender gave |
| still not taken at the third failure in a row | `kernel.refused` with the reason. Nothing of it had begun, so it may be sent again |
| sent while the service is away | the same, at once |

The last two follow from [`kernel.consumer.away`](40-bus.md#consumers-and-groups) `{consumer, reason}`. Only whoever looks after a reader
knows that it is not coming back for now, so the host says it and the kernel does the rest. A request that another
group can still take is left to that group. Plain messages and the group's place in the record are kept. The consumer is
back as soon as it, or one it opened, sends or reads again. Any caretaker may use the act for any consumer. It names no
plugin and asks the gate as every verb does.

A service opened again also finds the answers to calls its lost handle made. They are about its consumer, and it reads
them as any message about it.

## When a plugin goes

A group records which service declared it last. At the next open the [host](../../src/Daoris.Host/ExtensionService.cs)
ends the groups of services that left with their plugin, and requests to them are refused at once. A plugin that is
listed but failed to load is away for that run: its groups keep their place and their plain messages for when it is mended,
and requests are refused with what went wrong, where they would wait in silence.

A conversation whose driver left with its plugin keeps its work. When it next needs the driver it stops, and its row says,
in the window's language, which driver is missing and that it can go on once that is back. It is not given to another
provider. The turn it was cut off in and the messages behind it wait. Once the driver is back, Resume takes them up in
the same conversation
([test](../../tests/Daoris.Host.Tests/ExtensionTests.cs),
`A_session_whose_driver_was_removed_says_so_and_goes_on_once_it_is_back`).

## What this does not do

- An answer on its way back passes no interceptor. To alter one, ask the service behind and answer in place.
- No interceptor can be required. If a rule must always hold, make it a [permission rule](39-configuration.md).
- Plugins open after the core services, and the window does not wait for them. An interceptor sees nothing sent before it
  joined, or between its fall and its return.
- A service that is attached and has stopped reading without failing is not noticed. A reading made of several loops should
  end with the first that fails. A service that never finishes opening is not noticed either.
- Installing, removing or switching off a plugin takes effect at the next start.
- A consumer opened with `OpenAsync` cannot send its service's exclusive publications.
- The window does not show in which order two plugins that stand before the same kind have a message, nor what an
  interceptor decided. The charter gives the order. The record holds each change and refusal.
- The core's own services are in the kernel's reading, but the window shows only what plugins brought.

`A_fallen_service_is_opened_again_and_whoever_asked_meanwhile_is_served_or_told_it_is_not_there` follows one service through
each row of that table, and `A_press_an_interceptor_changed_is_still_the_same_press_when_it_is_tried_again` a press sent twice.
The [behaviour test](../../tests/Daoris.Host.Tests/ExtensionTests.cs)
(`A_plugin_with_no_display_drives_serves_follows_and_stands_before_other_services`) installs one plugin that does all of
this, including sending a session the person started to the driver it brought.
`Settings_shows_what_a_plugin_with_no_display_does_now_beside_what_it_says_it_can` follows what Settings shows of one
through a message in hand, its interceptor leaving, a session on its driver, and its handle going.
