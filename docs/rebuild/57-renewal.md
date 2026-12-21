# 57. One request across agents

Design adopted 2026-12-21 under [D42](../decisions/D42.md). This is the target for the first whole
responsibility in the [new order](../../ROADMAP.md#the-order-by-goal). A claim that the product does it
needs a run. [Note 54](54-layers.md) records the layers that existed at the start.

## What the person sees

The person gives an agent some material and says what they want. They can leave, return, amend the
request or stop it. They can see who is working, what needs a decision and what came back. When the
work is complete they get the result itself and a short account of what was checked and by whom.
The account can stay beside the result. A request for two sentences should yield two sentences.

A project may consist of conversations and material the person supplied. The agents may use a folder
or a particular tool when the work calls for it. The person need not name a project, tool, role,
repository or way of checking before asking for help.

## A concrete test of the design

Someone wants a draft announcement for a Saturday book club. They give three messages. On Monday
the plan was 2 pm in the small hall on the first floor, with a book each member has read. On Wednesday
the venue changes to the reading room on the third floor. On Thursday the host says a handwritten
excerpt can replace the book and there will be no projection. The person wants a source line and a
draft only.

While another agent is checking the draft, the person adds “Half an hour later. Make it two sentences
for the group. Leave the internal notes out and don't send it.”

One acceptable result is “Come to the third-floor reading room at 2.30 pm on Saturday for book club.
Bring a book you've read or a handwritten excerpt to share.” A checker can explain which information
changed and which stayed in force. The person can see the sources separately. Nobody has sent the draft.

The agent decides what the three messages mean. There is no rule about announcements, weekdays or the
number of sentences in Daoris. A grant to send a message and a request to draft one are different things.

## What must survive a handoff

| Evidence | What it establishes |
|---|---|
| Original words, material and later instructions, in order, with their sources | The next agent can distinguish what the person changed from an agent's interpretation. The original remains available. |
| The work each agent took on and what it was given | A replacement can pick up the work. The checker can see the request and grounds for judging it without inheriting the author's private trail. |
| A particular result and the instructions it answers | The checker knows what to inspect. A late answer to an earlier request cannot finish the current one. |
| Independent judgement and its evidence | The result's author cannot accept it. The actual maker, model and effort where known are visible. A fallback is disclosed. |
| What remains owed, to whom and why | A restart can recover the next action. A stop stays stopped. An uncertain outcome stays visible until resolved. |

An amendment keeps the identity of the work. It can change the intended result after a draft or even
after a previous result was accepted. The previous result and judgement remain true of their own
version. A new judgement is needed for the changed request. A late response must never silently replace
the current result. Where a decision requires the person, show the decision and its effect in plain words.

## Responsibilities and boundaries

The [kernel](36-microkernel.md) supplies committed facts, ordered reads and the lifecycle of requests.
It has no notion of what counts as a good announcement. Configuration supplies the agents' settings.
The runtime and drivers give agents their working context and report who actually ran. The collaboration
logic associates the person's words, each handoff, the result and its judgement. The surface makes that
record usable and allows the person to intervene. The same operations must work after the window reopens.

Keep one source for the effective request. A writer may also need its notes, a checker may need project
decisions, and a recipient may need only the final text. Those differences do not justify three separate
interpretations of the person's changes. The checker's independence concerns the author's private context,
not the person's instructions.

The development project is a useful second example. Its result can be a change on a particular line.
Its own [requirements](../../daoris.json) then apply, including proof in a clean copy and review of the
change against the effective request. The same project can ask for a discussion or a draft without
asking anyone to change a file. A repository's presence does not decide what the person meant.

## The comparison

Claude Fable 5.2 and DeepSeek Flash each received the same eleven goals without this tree. Both put a
durable account of work and independent checking before expanding the team. Fable's first example
required a repository. DeepSeek allowed ordinary material but deferred changing direction. Either
restriction loses part of the example above. A separate Claude Opus 5.5 session compared DeepSeek's
proposal with Fable's earlier purpose-only design and the current system. That session used the
19 December version while the new answer was pending. The two Fable proposals count as one maker's view.

The existing record and independent readers give a starting point. Neither another store nor a
permanent sequence of planner, writer and reader roles follows from the goals. What matters is the
record of the request and the independence of the judgement. Keep the person's settings in charge
of which agents can take the work.

## Evidence for accepting the whole

Use the same request throughout. Start from ordinary material without a repository. Have a second
agent receive the first draft, amend the request, then deliver the old verdict late. Close and reopen
while work is outstanding. Verify that the current request and the checked draft agree, that the earlier
verdict cannot complete it, and that a second reopening does not repeat the work. Exercise stop on a
repeat of this scenario. Show the result, its sources, the actual participants and any missing evidence.

Use controlled agents and a controllable clock for reproducible orderings. Then run the example with
real agents from two makers. Record the person's decisions, the actions of any stand-in, and automatic
retries separately. A single instruction affecting several agents is one intervention. A seat identifies
the channel only. Count preparation outside Daoris, too. If someone has to rewrite a brief, assign
the next agent, remember a correction or assemble the final text by hand, name that gap in the run.

The proof for this responsibility and the outstanding [window run for a development project](../../ROADMAP.md#s1-the-loop-passes-once-for-real)
answer different questions. Record each separately.

## Observations on 21 December 2026

The stand-in prepared the example in Chinese, set up a fresh local home and operated the Host's
console. No person took part in these runs. The stand-in chose the two accounts and their order
in the machine settings. Each run had its own record. The same task number in two records refers
to different work. No repository was registered.

These were the words and material in the request for the announcement.

> 帮我把这三条活动记录整理成一份周末读书会的通知。把时间、地点和要带的东西写清楚，附一行说明你参考了哪些记录。只给我看草稿。
>
> 1. 周一的筹备记录写着，周六下午两点在一楼小厅交流，每人带一本自己读过的书。
> 2. 周三的场地确认写着，一楼小厅维修，读书会搬到三楼阅览室，开始时间不变。
> 3. 周四的主持人留言写着，可以带手写摘录替代原书。现场不安排投影。

The amendment changed both the time and what belonged in the draft.

> 刚收到消息，推迟半小时。改成两句话的群公告，别把内部记录写进去，也不要替我发出去。

For example, on task 145 all five sessions received Thursday's message. Only sessions 356, 442
and 546 received the amendment. It removed the source line from the announcement. The record
still contains the three messages.

- **The first attempt stalled.** At `dbe8b48` the request still supplied a title and a role.
  Work accepted task 235. Copies required a repository and branch. In 150 seconds it refused
  1,149 takes, with one retry per refusal and no agent session. The stand-in quit. A test with a
  substitute for Copies had passed because the substitute supplied the room the product lacked.
- **A draft came back.** With the room and the words-only entry in the working build, the
  stand-in supplied just the request and material, then one amendment as the first reader
  started. On task 144 the two writers (161 and 323) ran Claude Sonnet 5.5. The provider
  reported the model and left effort unconfirmed. The first reading (258) stopped. The second
  reader (401) ran GPT-6.3 Astra at high effort and passed the new draft without fallback.
  The change took effect for both the second writer and the second reader. The recorded input
  to each reader contained its own draft and the original material. The new reader's input
  omitted the first draft. Work retried once while the old reader released the folder.
  In about 25 seconds the result gave Saturday at 2.30 pm in the third-floor reading room and
  both choices of what to bring. No message was sent. One room was taken and removed. After
  closing and reopening, the same draft and judgement came back with no fifth session.
- **Reopening during a reading failed.** On the same build in a fresh home the stand-in waited
  until the first reader (225) was working before amending the request. Its turn started at
  record 275, the amendment was at 278 and the model report at 288. The second writer (309)
  and reader (412) received the amendment. The stand-in quit normally during that reading.
  On reopening, the draft remained, with the request left for the person because the folder
  lease had ended at restart. It had no passing verdict. This run tested an interruption that
  reopening after completion could not reveal.
- **A replacement reader finished.** With recovery in place the stand-in repeated the
  interruption on task 145. One request, one amendment, a normal quit and a reopen sufficed.
  The original writer (162) and replacement writer (356) ran Claude Sonnet 5.5. The first
  reader (267) stopped on the amendment. During the second reading (442) the stand-in quit.
  That session failed on reopening. Work sent a replacement (546) the exact same new draft,
  all three sources and the amendment. Neither new reader received the old draft. The
  replacement ran GPT-6.3 Astra at high effort and passed the new text without fallback.
  There were two automatic staffing retries, one room taken and removed, and no refused
  takes. About 33 seconds elapsed from opening the request to receiving the result, including
  the interruption. Reopening once more left the session count at five. The returned text was
  “【草稿】本周六读书会推迟半小时,改为下午 2:30 开始,地点在三楼阅览室。请每人带一本自己读过的书(也可以带手写摘录代替),现场不安排投影。”
- **Stop persisted.** In a separate home the stand-in stopped the writer during its first turn.
  The driver reported a provider only. One session started, one room was returned and removed.
  Reopening showed the stopped outcome, no result and no second session.

The stand-in did not write an agent brief, pick a successor, approve the wording or move text
between agents. These observations come from development builds during this change. They cover
the console seat and the local record. The scripted test controls the arrival of a late verdict.
The real run can show a cancelled turn but cannot force that particular ordering.

### Returning to a finished request

The next runs used separate working folders for the writer and the reader. A first run exposed a
problem before the stand-in could ask for a further change. The machine named a Claude default and
a Codex alternative. The starter reader chose Codex and inherited the Claude model. On restart
session 533 reported `modelNotFound` for `sonnet`. The draft came back without a verdict and the
task waited for the person. This is why a starter crossing providers now uses the matching
alternative's model and effort, clearing either when absent.

The stand-in repeated the request on a fresh home with the same settings, then returned to the
finished request. These numbers refer to task 144 in that home alone.

| What the stand-in did | What the product did |
|---|---|
| Gave the original words and three messages | Writer 162 handed a draft to reader 244. |
| Asked for the half-hour delay while 244 was working | Work stopped 244. Writer 296 submitted the new draft to reader 430. |
| Quit while 430 was working and reopened | The interrupted turn ended without a model report. Reader 531 received exactly the input of 430 and passed the 2.30 pm draft. About 28 seconds had elapsed since opening the task. |
| Reopened the completed work and said “刚才那版先留着。现在把时间定到周六下午三点整，其他要求不变。仍然只给我看草稿。” | Writer 726 and reader 809 received both amendments. They returned a checked 3 pm draft in about 16 seconds. |
| Asked for the history, quit, reopened and asked for it again | The same seven sessions and both approvals remained. The history paired 296 with 531 and 726 with 809. |

All seven sessions got the three original messages. Each writer ran Claude Sonnet 5.5 with effort
unreported. Readers 244, 531 and 809 reported GPT-6.3 Astra at high effort. Both approvals reported
no fallback. The record shows two amendments, one automatic replacement reading, five folders taken
and five removed. No reader used a writer's folder. Nobody sent the announcement.

The later result was “本周六下午三点整,读书会在三楼阅览室举行,请大家准时到场。请每人带一本自己读过的书来交流,也可以用手写摘录代替原书,现场不安排投影。”
The stand-in opened a copy of the settled record in the Windows desktop, expanded the task and
found both models, the new draft and its findings. The task history still showed the earlier draft.
The console issued the requests. This window observation tests reading the result after reopening.

In a separate run the stand-in stopped the first reading while session 264 was working. The writer's
text stayed available without a passing verdict. Both folders were removed. Reopening showed the
stopped outcome and the original two sessions.

### Keeping the approved wording

A history available to the person alone did not let the next agents keep an approved sentence
word for word. A repeat in another fresh home used the same initial material, delay and restart.
After the first approval the stand-in asked “请逐字保留上一版的第一句话（含标点）。第二句直接换成‘请带一本读过的书或一份手写摘录。’不要加引号。仍然只给我看草稿，别发出去。”
Both the new writer (754, Claude Sonnet 5.5, effort unreported) and the new reader (856, GPT-6.3
Astra, high effort) received the approved wording. The person could see that a replacement reader
had been requested on restart. The stand-in compared the two sentences literally after reopening.
The first, including punctuation, was unchanged. The second was exactly the supplied replacement.
Both approvals remained in the history.

> 本周六的读书会推迟半小时，改为下午 2:30 开始，地点在三楼阅览室。请带一本读过的书或一份手写摘录。
