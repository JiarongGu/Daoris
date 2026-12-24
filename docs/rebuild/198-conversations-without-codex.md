# 198. Using the desktop without Codex

A person brought a schedule and needed a short invitation. The people working on it needed a way to ask one another, a
way to choose who answers next and a way to carry the schedule along. This is one use of [the first, fourth, fifth and
sixth goals](../purpose.md). Neither a repository nor a second maker was needed to begin.

## Which choice goes where

- The program description names its command, mode and how it reports [what ran](196-acp-desktop.md). The login may
  narrow or extend its list. The editor and the [live picker](195-live-choice.md) use the same account reading for the
  role in the conversation's workspace. The current maker comes first, followed by those with enabled accounts.
  A maker's alias is still a valid choice when it reports a more precise name
  in the reply. The reply keeps that name.
- A program can list an explicit `default` effort. Sending it and leaving the field out are two different requests.
  In that case the picker offers both. When the next model has no such level the choice becomes unspecified. Ranking
  it after the other levels used to turn a reset into the highest effort of a different model.
- A program with its own default model can be chosen by name alone. The runtime resolves that request just as it
  does at first start. Only a request with no choice asks for the role's order. A missing program or site is named
  as such even if a previous check had succeeded.
- Starting a different run uses the existing handoff inside the same conversation. The window can remember a
  choice during a turn. It sends it once work and queued messages finish. Closing the window drops that pending
  choice. The conversation and a change already accepted by the runtime outlive the window.
- Opening the conversation can wait for a long update of the host's view. The desktop starts the calls in order
  off the window thread. An asynchronous reply, including a folder dialog, leaves room for the next call to start.

## Checking the first message

The capture tool builds the test message once as an entry. Its Claude checks and its Codex recording filter use
`Entry.AfterPlain` to recognize the current message after history. The original Claude tape predates that label.
Replay updates only the client's input, alongside the existing adjustment of the client's tool list. Recorded
responses and files remain unchanged.

## A run on 2026-12-24

The test desktop had no Codex login or executable on its search path. The installed generic ACP extension used
`@agentclientprotocol/claude-agent-acp` 0.109.1 with an existing login. Account discovery returned 15 choices. A window
with only that account started a direct conversation from the directory. No sign-in flow was used.

| Step | Program report | Effective window | Observation |
| --- | --- | --- | --- |
| Ask when all three are free using an attached schedule | claude-opus-5-6, xhigh | 1,000,000 | The one shared hour |
| Change just the effort | claude-opus-5-6, high | 1,000,000 | The room |
| Change the model | claude-sonnet-5-6, high | 1,000,000 | Who could join last |
| Change the maker | grok-4.6, low | 256,000 | A room code that had only appeared in the file |
| Restart the host and ask again | grok-4.6, low | 256,000 | The headcount |
| Return to the ACP extension | claude-opus-5-6, xhigh | 1,000,000 | An invitation with the time, room, code and headcount |

All six replies belonged to one conversation. A request for an absent driver was refused and the conversation
continued. The windows in the table are observations from this run. They do not set defaults for other accounts.

In the WebView window a draft survived an effort change and a change of maker. Sending it produced a short reminder
with the room code on the chosen model. Selecting Sonnet 5.6, high, while Grok was drafting a checklist let Grok
finish it. Sonnet answered the next question with the original room code. At 478 pixels wide the maker list moved above the results and the adjustments
remained reachable. When the window shrinks with the catalogue open, the list keeps its active row in view.
The gallery repeats this with 355 models. Window automation used the built page on a local development origin
with the desktop host.

In another conversation the ACP agent asked a Grok agent for a venue and a code held only by the latter, received
the answer and wrote the notice. Two separate file requests stopped for the person's decision. Allowing once created
the requested file and refusing left the other path absent. This checks the two decisions for that adapter and login.
It says nothing about an unattended login or about programs with a different permission mode.
