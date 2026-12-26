# 道衍后台

道衍唯一的后台：一个普通的 Node 进程，没有窗口。agent、会话、许可、账号这些都[引用](../../packages/refs/README.md) Orca 和 DeepSeek harness 的实现，在这个进程里运行；Orca 的 `orcad` 和 DeepSeek harness 的 Host 都不启动。[内核和角色系统](../../packages/character/README.md)也在这里运行，几家的 agent 在房间里一起干活。

```sh
npm run build -w @daoris/host     # 打包到 apps/host/dist
npm test -w @daoris/host          # 打包，再测打包好的那份
node apps/host/dist/main.js --data <放数据的目录，写绝对路径>
```

在 Windows 上第一次打包要编两个原生模块，需要 Visual Studio 的 C++ 工具和 Python。编好会留着，它们的源码变了才重编。

## 怎么和它说话

标准输入输出上走 JSON-RPC，一行一条。它准备好时发来 `ready`；输入一关，或者输出没有人收了，它就停下 agent，存好，以退出码 0 退出。最多等 15 秒存盘，再等 2 秒让它启动的程序结束，到时候还没完就强行结束自己，这时退出码不是 0。

名字和 Orca 的一样，`accounts.` 开头的和 `agentSession.keepWaiting`、`stopTask`、`list` 是道衍的。没有东西可答的方法答 `{}`，做不到的答一个写明原因的错误。全部名字、参数和答复的类型在 [`src/actions.ts`](src/actions.ts)，窗口直接用它。

| 方法 | 参数 | 做什么 |
| --- | --- | --- |
| `makers.list` | 无 | 有哪几家的 agent：`agent`、叫什么 `name`、有哪几种许可 `permissions`，空的是从来不问的，账号是不是由道衍管几个 `accounts`，看不看图 `pictures` |
| `file.read` | `path`（绝对路径） | 一个文件的全部内容，答 `base64`。超过 20 MB 不读 |
| `file.readOn` | `path`，可省的 `from`（上次读到哪） | 还在写的文件里新添的，答 `base64`、从哪读到哪 `from` 和 `to`、一共多大 `size`。第一次、一次添了超过 512 KB，或者文件重新写过，就只读末尾那 512 KB |
| `file.keep` | `name`、`base64` | 存下一份要跟话一起给的附件，答 `path`，放进 `room.say` 的 `files` |

### 对话

| 方法 | 参数 | 做什么 |
| --- | --- | --- |
| `agentSession.create` | `agent`、`workspace`，可省的 `permission`、`model`、`effort`、`account` | 开一个会话，答 `sessionId` |
| `agentSession.modelCatalog` | `agent`，可省的 `workspace` | 那一家有哪些模型：`models` 里每个有 `id`、`label`、`isDefault`，有的还有 `description`、能调的力度 `efforts` 和默认的 `defaultEffort`。`efforts` 没有是那一家不说，空的是不能调。没有现成的单子就启动它的程序去问，最多等 30 秒，问不出来是空的 |
| `agentSession.send` | `sessionId`、`text`，可省的 `pictures`（图的路径） | 发一句话 |
| `agentSession.subscribe`、`unsubscribe` | `sessionId` | 开始或停止收 `agentSession.event`：回答、问话、一轮的开始和结束。`mayChange` 和 `commands` 说的是眼下所有没答的许可询问，见下面 |
| `agentSession.respondToApproval`、`respondToQuestion` | `sessionId`、`itemId`、`expectedRevision` 和答复 | 答复它的许可询问，或者它提的选择题 |
| `agentSession.cancel` | `sessionId` | 中途停下。用完了在等的，停下后到点也不再接着做 |
| `agentSession.options` | `sessionId` | 用着哪个模型、哪档力度、哪种许可，和模型装了多满 `filling` |
| `agentSession.stopTask` | `sessionId`、`taskId`（`children` 里的 `providerId`） | 停下它留在后台的一件，不碰正在做的这一轮。停不了就报错 |
| `agentSession.history`、`list` | `sessionId`，可省的 `limit`；无 | 看以前的内容，不写 `limit` 时是最近 40 条；列出会话 |
| `agentSession.keepWaiting` | `sessionId`、`turnItemId`、`resetsAt`、`on` | 用完了在等的会话，`on` 为 `false` 时到点也不自己接着做，为 `true` 时恢复。前三样从 `agentSession.status` 里来 |
| `agentSession.rewindCheckpoint` | `sessionId`、`itemId` | 退到这句话之前，会动哪些文件，见[退回](#退回和删除) |
| `agentSession.rewind` | `sessionId`、`itemId`，可省的 `restoreFiles`、`seen` | 退回。文件一起退的，答里的 `filesRestored` 说退成没有 |
| `agentSession.delete` | `sessionId` | 删掉会话，连它的回退点 |

上一句没答完就又发的话先排着，照 Orca 的做法。它不在 `items` 里，在事件和 `history` 的 `queuedMessages` 里：每次都是整张单子，没变就不带。窗口要把排着的显示出来，因为 agent 被停下或者后台重开以后它还排着，人再说一句新的，新的会先送到，排着的随后才送。

事件里的 `backgroundTasks` 是它在这一轮之外还开着的：留着跑的命令、派出去的下手。`children` 每个有 `kind`、`description`、`state` 和能不能停 `stoppable`，`finishedRuns` 是刚做完的下手。没变就不带，`null` 是没有。各家报告多少就有多少，`incomplete` 表示还有没列出来的。下手自己做的步骤也在 `items` 里，带着 `agentId`。

`agentSession.status` 不用订阅，每个会话的状态一变就发来：`sessionId`、`agent`、`status`（在干活是 `working`，等人答复是 `attention`，闲着是 `idle`）、`accountId`（这一次用的哪个账号，还没有账号或者那一家只有一个时是 `null`），用完了在等时还有 `usageLimitContinue`。

### 账号

Claude 和 Codex 可以各有几个账号。`agent` 写 `claude` 或 `codex`，`accountId` 从 `accounts.list` 里来。

| 方法 | 参数 | 做什么 |
| --- | --- | --- |
| `accounts.list` | 无 | 两家的账号，见下面 |
| `accounts.subscribe`、`unsubscribe` | 无 | 开始或停止收 `accounts.event`，里面的 `makers` 和 `accounts.list` 答的一样。开始时先答一份现在的 |
| `accounts.refresh` | 无 | 马上重读额度，答新的一份 |
| `accounts.add` | `agent` | 登录一个新的，答 `accountId`。正在用的不变 |
| `accounts.signIn` | `agent`、`accountId` | 重新登录这一个 |
| `accounts.cancelSignIn` | `agent` | 不登了，正在等的那次 `add` 或 `signIn` 会答错误 |
| `accounts.rename` | `agent`、`accountId`、`name` | 起名，`null` 去掉名字 |
| `accounts.order` | `agent`、`accountIds` | 排先后，要写全 |
| `accounts.select` | `agent`、`accountId` | 现在就用这一个 |
| `accounts.remove` | `agent`、`accountId` | 拿掉，连它的登录一起删。正用着它时，改用登录着的里面排在最前的那个 |
| `accounts.useComputer` | `agent`、`use` | 许不许用这台电脑上本来的登录，下次打开后台才生效。Claude 和 Codex 不行，见[下面](#账号和登录) |

`accounts.list` 按家答，每家的 `accounts` 照人排的先后。一个账号有 `email`、`name`、`workspace`、`needsSignIn`、`selected`、`limits`，用完了的还有 `usedUp.until`（什么时候恢复，说不准时是 `null`）。`limits` 是上一次读到的，没读过时没有：`session` 是 5 小时的，`weekly` 是一周的，各有 `usedPercent` 和 `resetsAt`；`status` 不是 `ok` 时 `error` 说为什么。

时间都是 1970 年以来的毫秒数。

## 房间

伙伴、职责、项目和房间都用编号指。`add` 返回 `{ id }`，`change` 只写要改的那几项，写成 `null` 是去掉那一项。

| 方法 | 参数 | 做什么 |
| --- | --- | --- |
| `companion.add`、`change` | `name`、`nature`（性子） | 建一位伙伴 |
| `role.add`、`change` | `name`、`work`（活是什么）、`maker`（哪家 agent，和上面的 `agent` 一样），可省的 `model`（哪个模型，不写就用那一家默认的）、`permissions`（和上面的 `permission` 一样）、`askFirst`（要许可时先问谁：一位伙伴，或者在座的哪个职责） | 建一个职责 |
| `project.add`、`change` | `name`，可省的 `rules`、`folder`（绝对路径）、`roles`、`companions`（`[{ companion, role }]`，常来的伙伴）、`memory` | 建一个项目 |
| `cast.list` | 无 | 列出人的编号，和所有伙伴、职责、项目、房间。每间房带着列表要显示的：第一句 `first`、最后一句 `last`、在哪个文件夹干活 `folder`、在座的几位，谁从什么时候起在干活（`since`），排着的话 `queue`。`name` 是人起的名字；没有时用 `title`，是第一句话送到以后让那一家的程序另外起的，起不出就没有 |
| `room.open` | 可省的 `name`、`project`、`seats`（`[{ companion, role, choice }]`） | 开房间，返回 `{ id, seats }`。不写 `seats` 就请项目常来的伙伴 |
| `room.change` | `id`，要改的 `name`、`pinned`、`archived`、`read`（人看到第几号） | 改房间的名字，和它在人的列表里怎么放 |
| `room.bring` | `room`、`companion`，可省的 `role` | 请一位进来，已经在的换职责 |
| `room.choose` | `seat`，可省的 `maker`、`model`、`effort`、`permissions` | 这一位在这间房里改用什么，盖过职责写的，别的房间不变。每次给全，没写的照职责。许可职责也没写的，就是每次都问；模型和力度职责也没写的，会话里现在是什么就还是什么。同一家就在原来的会话里从下一轮起用，许可马上生效；换了一家，人下一次说话时就开新会话，说过的话都带过去，旧的那段同时收掉。在那以前原来那一家还可能自己做起来：这时说的许可比它现有的紧，它也照办，松的不给它 |
| `room.read` | `room` | 在座的几位，说过的话，和他们互相问过的事 `asked`：谁问谁、问什么、怎么答的，`passed` 是留给了人，`until` 是到什么时候，要许可的还有 `leave`，和它在问的那位的会话里是哪一条 `mark`。哪一位在等额度，它的 `waits` 里写着 |
| `room.say` | `room`、`text`，可省的 `to`（座位编号的列表）、`files`（附件的路径）、`later` | 人说话。图给看图的那几家直接看，别的附件告诉它在哪。`later` 为 `true` 时，要听的几位都做完手上的再说；都闲着就马上说。不写 `to`，在座的都答。对方正干着活，话就插进它这一轮，怎么插由 Orca 照各家的做法定 |
| `room.takeBack`、`sayNow` | `room`、`id` | 排着的一句：拿回来，答 `was`；或者不排了，现在就说。有人被停下或者没做成，排着的就不自己往下送，等人再说一句或者按 `sayNow`。后台重开以后也一样 |
| `room.stop` | `seat` | 停下这一位，别人不受影响。它留在后台的命令和派出去的下手也一起结束，这是 Orca 的做法。在这之前说的、它还没拿到的话不会接着送，下次跟它说话时一起带上 |
| `person.waiting` | 无 | 等人决定的事。`notes` 是先问过的同事怎么说，要许可时 `detail` 是它要做什么，见下面的“许可” |
| `person.answer` | `question`（那件事的 `seq`），加 `choice` 或 `text` | 人的决定。要许可时只写 `text` 算拒绝，话会带给支持的 agent |
| `memory.history` | `companion` 或 `project` | 记过的每一条：谁记的、听谁说的、从哪天起、被哪条换掉 |

后台自己会说五件事：

- `room.changed`：一间房变了，给它在 `cast.list` 里的那一条：有人说了话、开始或做完一件事、问了同事，或者改了名字。某一位的活在哪段会话里（`session`），刚知道时也说一次，窗口从那时起就能跟着看。
- `room.said`：有人说完了一段。`re` 是答的哪一条，人自己的话不重复说。`text` 为空是做完了但没写字；`failed`、`stopped` 表示没做完；停下时 `unheard` 列出它还没拿到的话的 `seq`。有 `ended` 的一条说的是旧会话收掉时停了什么，是命令就写命令；空的单子是它正自己做着、还看不出在做哪一步。
- `room.writing`：某一位写到哪了，每次给全文。
- `room.waits`：某一位在等额度。`waits` 里的 `maker` 是等哪一家，`until` 是等到几点，那一家没说时是 `null`；不等了，`waits` 就是 `null`。
- `person.waiting`：等人决定的事变了，每次给整张单子。

每一位在自己的会话里干活，编号是座位的 `session`，agent 拿到第一句话以后才有。要看它用了哪些工具，用上面的 `agentSession.subscribe` 和 `history`。

- **话。** 人的每句话都会在房间里得到答复，失败和停下也会说出来。连着说的话一批一批送，前一批到了才送下一批。对方正在答同事时，人的话等它答完再送。没送到 agent 手里的，下次连同新的话一起送。对方正等着同事时人开了口，它就先不等，好早点听到。先后看它是哪一种：
  - Claude，和 Orca 要先停下才能把话给它的几家，一听到人说话就丢下手里的事，还当成是人不让做。所以等手里的 `ask_colleague` 和 `remember` 落定了才把话送进去，最多等 5 秒，等许可的时间不算。5 秒后还没落定，话照样送，并说明没有人拒绝、可以再做一次。
  - Codex 这类接着做，到下一步才读。所以先把话送进去，再让 `ask_colleague` 交回，它下一步就读到。5 秒后还没读到，再问就照常等同事。
  - 它自己别的工具会不会被打断，由 Orca 和那一家定。
- **自己做起来。** agent 有时没人叫也会开一轮，例如 Claude 留在后台的命令跑完了，它醒来接着做。后台照 Orca 记的认：这样的一轮，`userItemId` 是它自己。一开头就算这一位的一轮，和被叫起来的一样。它正干着房间的活时冒出来的，并进手上这一轮一起答复；它正答着同事，同事只拿到自己问的，它自己做的那份另外进房间。什么也没说没做的，例如重开以后只是记下“上次的命令没跑完”，房间里不提；人的话正赶上这时候，答在它的下一轮里，也只进房间一次。哪一家会这样，Orca 报了就算，不按厂家分。
  - 上一轮没做成或者被停下以后，在有人再说话之前，Orca 不替它另开一轮，它做的落在所有轮之外，什么时候完也不说。后台把这些也归成它自己的一轮：说完话 5 秒、做完别的 30 秒再没有动静，就算完。Orca 分不出一句话是说完了还是说到一半，停过 5 秒又接着说的，后面那半另起一条进房间。说过的那次失败不再说一遍。
  - 换了厂家或者改了职责，在下一次叫到这一位以前，旧会话里醒来的仍由原来那一家做完，看得见、停得下、要许可进待办、说的话进房间，模型和许可照旧会话自己的。这中间人说的话等它做完，再交给新的；要马上换就先停下。
  - 叫到新的那位时，旧会话先收掉：它的程序、留在后台的命令和派出去的下手一起结束，等额度的也不再等，由 Orca 证实程序退了才开新会话，证实不了就说没做成。停了什么记进房间，也告诉新的那位。从这以后，这一位只有一个在干活。旧会话的记录留着。
- **工具。** 每一位多两样 MCP 工具：`ask_colleague` 问在座的同事，`remember` 记住一件事。它们由后台在本机回环地址上提供，agent 问能不能用时后台直接答应，不问人。Claude 的询问写着工具的全名，照它认；别家的看同一轮里正在进行的那次调用，名字和参数都对得上才算。分不清时照常问人，别的服务里同名的工具也一样。同事 45 秒内没答完，或者人开口了，工具先交回，agent 在同一轮里用原话再问一次就接着等，不会问成两件事。那一轮结束以后再问，同事会被问第二次。后台重开以后，窗口先直接对它的会话说话，它也带着这两样；但这两样要在房间的一轮里才能用，平时用会答一句现在不在干活。
- **许可。** 职责写了 `askFirst`，就先问那位同事。同事只能批这一次，长期有效的和标了只有人能答的都到人这里。同事和人看到的是同一件事：
  - `detail.calls` 是要许可的那次调用，每个写着工具名 `name` 和原样的参数 `input`，例如哪个文件、写什么进去。怎么显示由窗口定。`tool`、`command`、`file`、`mayChange` 是其中看得出来的几样，`command` 只有真是运行命令的才有，别的工具的参数碰巧叫这个名字不算，`reason` 是为什么要问，`refusals` 是哪几个选项等于不准。提选择题时 `detail.kind` 是 `choice`，`open` 说能不能用自己的话答。
  - `certain` 为 `false` 表示认不准是哪一次，例如询问只写着文件名，同一轮又有别的调用在进行。这时 `calls` 是可能的几次，全部列出，`mayChange` 一定是 `true`，`shown` 是那一家自己的说明。
  - 同事读到的也是整份参数。单段超过 20000 字的从那里截断，写明一共多少字、全文在人这里。
  - 走 ACP 的几家，参数超过 16 KB 时 Orca 在做完以前只留开头，`input` 就成了 `{ truncated, byteLength, head }`，人这里也没有全文。
- **卡住。** 被问的同事 10 分钟没有动静，也没有命令在跑，问题就转给人。等额度不算没有动静。
- **用完额度。** 房间里的一轮碰上用完，照[下面](#额度和用完了怎么办)换账号或者等，做完了才答复，不当成失败说出来。中间强行结束再打开，接着等，原话不再说一遍。那一家没说什么时候恢复的也等着，等到有别的账号可换，或者人再说一句。换过去的账号没有登录，也由 Orca 接着往下找。只有不会再自己接着做了，才说失败：连着换或等了 5 次、程序起不来、有人在它的会话里取消了，或者停在一个没有登录的账号上。最后这种会说出要重新登录哪一个；登录好或者改选别的以后，它不会自己做起来，再跟它说一句才接着做。刚换到没有登录的那个，人正好说了话，Orca 就不再往下找，哪怕后面还有能用的，也会要人登录这一个。不想等就用 `room.stop`。等的时候改了职责，这一轮仍由原来那一家做完，要马上换就先停下；这中间后台重开过，就直接由新的做，原来的不再等。只有 Claude 和 Codex 这样，别家用完了照旧说失败。
- **模型。** 写了那一家没有的，`role.add` 和 `role.change` 就报错，并说出有哪些。核对用的是没有项目时的单子，所以只在某个项目自己的设置里才有的模型写不进职责。问不出单子时照收，由那一家的 agent 自己拒绝。
- **改了从哪起算。** 职责一改，包括换厂家、换模型，就换新会话，说过的话都带过去。项目的 `rules`、伙伴的 `nature` 改了，从下一个会话起算。

### 记忆

用 [lyntai](https://github.com/JiarongGu/lyntai) 存在 `memory.db` 里。伙伴的那份跟着伙伴走，只有它自己找得到。项目的那份由 `memory` 决定：

| `memory` | 存在哪 |
| --- | --- |
| `daoris`，不写也是它 | 这台电脑上，在这个项目里干活的都找得到 |
| `none` | 不存 |
| `documents` | agent 直接读写项目目录里的 `AGENTS.md` 和 `docs`，跟着 git 走。目录要是一个 git 仓库 |

记的时候如果和现有的某条相近，工具会先列出来，由说话的 agent 说明是换掉还是并存。换掉的留作历史。没有接向量模型，所以只按字词找，标成“每次都要”的惯例不用找，每一轮都带上，一条不漏。这样的惯例伙伴和项目各最多 200 条、共 8000 字，再多就不收，由 agent 告诉人，合并几条或换掉旧的才能再记。

## 账号和登录

**登录在那一家自己的页面里完成。** `accounts.add` 在 Windows 上打开那一家的命令行窗口，它再打开浏览器，后台等到登完才答。用的是 PATH 上装好的 `claude` 或 `codex`，读 Codex 的额度也用它，`host.json` 里指定的程序管不到这两处。Codex 重新登录时换了一个人，这个账号就变成那个人的；Claude 会拒绝。

**选用哪个账号，对这一家的所有会话都算数。** 一家的账号共用一份对话记录，所以换了账号，同一段对话接着聊。第一个账号加好就用它，后加的都排着等，不会换掉正在用的。

**Claude 和 Codex 只用在道衍里登录的账号，不用这台电脑上本来的登录。** 要用同一份订阅，就用 `accounts.add` 再登录一次，效果一样。道衍不读 `~/.claude` 和 `~/.codex` 里的登录和设置，也不往里写；`CLAUDE_CONFIG_DIR`、`CODEX_HOME` 这类变量把它们指到别处时，那里也不碰。启动时不运行 PowerShell 的配置文件。只有技能目录会看：Claude 列不出自己的命令时，Orca 改读主目录里各家的 `skills`，这两处也在内。几个账号共用的对话记录，在数据目录的 `accounts/.claude/projects` 和 `accounts/.codex/sessions`。

**环境变量里的密钥不传给 agent，也不带进登录窗口。** `ANTHROPIC_API_KEY`、`OPENAI_API_KEY` 这类会盖过选好的账号，或者换一种方式付钱，后台一启动就收走，名单用 Orca 的。别家选用了本机的登录，才拿得到这些密钥。名单里有 `AWS_`、`AZURE_` 开头的和 `GOOGLE_CLOUD_PROJECT` 几个，所以 agent 在命令行里用云服务，也拿不到写在环境变量里的登录。

**别家只有一个账号。** 它的目录是数据目录的 `accounts/<名字>`，后台用那一家自己的变量指过去。`accounts.add` 管不到它们，现在要人自己在命令行里登录：把同一个变量指到同一个目录，再运行那一家的登录命令，例如：

```powershell
$env:GROK_HOME = '<数据目录>\accounts\grok'; grok login
$env:XDG_DATA_HOME = '<数据目录>\accounts\opencode\data'; opencode auth login
```

- `accounts.useComputer` 选了，那一家就改用本机的目录，也拿得到环境变量里的密钥。只是换个地方，不搬也不链接什么。
- `agentSession.create` 的 `account` 可以另指一个目录，要写绝对路径。OpenCode 的两个名字共用 `accounts/opencode`，不能另指，它自己的设置文件仍然读本机的。
- **Antigravity 不听这个目录。** 没选用时，它也用这个人自己的 `~/.gemini` 和那里的登录，Orca 还把每段对话的目录链接到那里。
- Kiro、Muse 和 Copilot 的登录，照 Orca 的代码看，不全在这个目录里，没选用时也可能用上本机的。
- 后台启动时，Orca 会看一眼 `~/.grok/auth.json`，只为知道登录过没有，不往外发。

## 额度和用完了怎么办

额度照 Orca 的频率读：`accounts.subscribe` 之后，正在用的账号约 15 分钟一次，别的账号只在开始看的时候读一次。要新的就用 `accounts.refresh`，每个都重读。Claude 的问 `api.anthropic.com`，Codex 的问装好的 `codex` 和 `chatgpt.com`。带着账号时，后台自己只联这两处。

一轮做到一半用完了，那一轮以失败结束，接着：

1. 照人排的先后，从现在这个往后找，到底了绕回开头，换到第一个有余量的账号；读不到额度的放在最后试。在同一段对话里让 agent 从停下的地方接着做，原来的话不再说一遍。对话里留一条“Moved to …”，`agentSession.status` 的 `accountId` 变成新的。换过去才发现那个账号没有登录，就再往下找；没有别的可换就停在那里，对话里说没有登录，是哪个账号看 `accountId`。登录好以后它可能自己接着做，也可能要人再说一句。
2. 都没有余量就等。`usageLimitContinue` 说在等什么：`resetsAt` 是这个账号恢复的时间，`continueAt` 是真正接着做的时间（和前者不同时才有），`switchResetAt` 是别的账号更早恢复的时间。`state` 是 `scheduled` 时到点自己接着做，`cancelled` 是人说了不要，`failed` 是试了几次都不成。
3. 等的时候登录了新的账号，或者人用 `accounts.select` 换了一个，马上接着做。再选一次本来就在用的那个不算换。
4. 等的时候后台被关掉或强行结束，再打开还在等。

到了恢复的时间，Orca 先等 15 秒，重读一次额度再动，所以会晚 15 到 40 秒；额度读不到时再多等 2 分钟。

所以窗口看到一轮失败时，要先看 `agentSession.status`：还有 `usageLimitContinue`，或者又在 `working`，就不是真的失败。连着换或等了 5 次还没做完，就停下等人。那一家没说什么时候恢复的，要等有别的账号可换，或者人再说一句。

这一套只有 Claude 和 Codex 有。

## 许可

`permission` 是 `ask`（每次都问）、`accept-edits`、`auto` 或 `full-access`（完全放行），各家 agent 支持其中几种，给了它没有的就报错，并说出它有哪几种。不写就是 `ask`。Pi 和 Auggie 从来不问，所以只能写明 `full-access` 才开得了。

- **每次都问**：`commands` 里是每个询问的整条命令，`mayChange` 列出可能改动东西的，人可以拒绝。只有看得出问的是哪一次调用、而且那次调用只是读，才不列进 `mayChange`，其余一律列上。道衍不会另外提醒命令里的变量是空的。
  - 询问本身不一定写着命令：Grok、OpenCode 这类只给一个标题，Claude 的超过 4000 字符会截断。这时命令取自同一轮里没结束的那次工具调用。只有标题而同时又有几次，就算分不清，哪怕标题和其中一次对得上：`commands` 里没有它，`mayChange` 里有。
- **完全放行**：道衍这边什么都不拦。目录变量为空的删除命令，例如 `rm -rf "$BUILD_DIR"/*`，会照样执行。

## 数据和进程

所有东西都写在 `--data` 指的目录里，临时文件也是，除非某一家选用了本机的登录，或者用的是 Antigravity：内核的记录在 `daoris.db`，记忆在 `memory.db`，没有目录的项目在 `rooms/<编号>` 里干活。登录信息在 `accounts` 和 `state` 里，这个目录不要给别人。

`host.json` 只认两样：`commands` 指定某家 agent 对话时用哪个程序启动，`computerSignIn` 列出选用本机登录的 agent。写了别的，agent 的名字写错，或者给 Claude、Codex 选用本机登录，后台说明原因，不启动。

一个目录只许一个后台：第二个会说出谁在用，以退出码 3 结束。前一个被强行结束的，后来的可以直接接手。

平时只有这一个进程。每个开着的会话多一个 agent 的进程；列模型、读额度、存回退点时会临时起几个很快结束的。没有守护进程。在 Windows 上，后台一结束，它启动的程序也跟着结束，被强行结束时也一样。

强行结束后再打开，会话都在。没答完的那一轮标成 `interrupted`，没答复的询问作废，并有一句话说明停在哪。Claude 和 Codex 已经写出来的都留着；Grok、OpenCode 这类走 ACP 的，正在写的那一段只留到上一次存盘的地方，可能丢掉大半。正常关掉时哪家都不丢。它不会自己重做，等人再说一句才接着往下。用完了在等的不算，那些到点自己接着做。房间里的不用等：没做完的那一轮会用原来的会话接着做，强行结束前没答的问题还在 `person.waiting` 里。人刚答完、答复可能还没到 agent 手里就被强行结束的，会再问一次。

## 退回和删除

每一轮开始前，Orca 把工作区的样子存进项目自己的 git 仓库。`itemId` 是人说的一句话，退回就是回到说这句话之前：它和它后面的都从对话里拿掉，agent 也不再记得。`restoreFiles` 为 `true` 时文件一起退，不写就只退对话。

文件要先看再退：

1. `agentSession.rewindCheckpoint` 答 `files`，每个有 `path` 和 `change`：`overwritten` 改回去，`deleted` 删掉，`brought back` 找回来。人在这之后自己改的也在里面。`path` 从工作区算起；工作区是仓库里的一个子目录时，只退这个子目录。退不了时 `canRestoreFiles` 是 `false`，`reason` 说为什么，例如 `non-git`、`no-checkpoint`、`workspace-busy`。
2. `agentSession.rewind` 带上它答的 `seen`。从看过到现在，文件又变了就不退，要重新看。

对话先退，文件后退，照 Orca 的做法。所以会有对话退了、文件没退成的时候，例如有个文件被别的程序占着，工作区里有目录链接，或者子模块里有新的提交。这时答的 `filesRestored` 是 `false`，这句话也不能再退一次，窗口要把它说出来。文件还是退之前的样子，除非答里还有 `filesPartlyRestored`：那是可能只退了一部分，`folder` 是哪个目录，`backupDir` 是原来那些文件的备份。想要的那一版还在这一轮的点里，用下面的命令找到它，再用 `git restore --source=<引用> -- <文件>` 拿回来。

被盖掉的还找得回来：看的时候会把当时的样子存成 `refs/orca/checkpoints/<会话>/now`，在工作区里用 `git show <这个引用>:./<文件>` 就能看，下一次看才换掉。git 忽略的文件不存也不动，也不列出来。工作区里另外的 git 仓库也一样，除非是子模块。分支和暂存区不变。Codex 很早以前开的对话退不了，会说明原因。

点存成 `refs/orca/checkpoints/<会话>/turn-<轮>` 这样的引用，两段都是哈希，`<会话>` 是会话号的 SHA-256 的前 24 位。平常的 `git push` 不会推出去。不是 git 仓库的目录不存。每个会话留最近的 30 个，再多就删最旧的，删会话时一起删。

```powershell
git for-each-ref --sort=-creatordate refs/orca/checkpoints   # 看有哪些，新的在前。git log --all 里也看得见
git update-ref -d <引用的全名>                                # 删一个
git for-each-ref --format='%(refname)' refs/orca/checkpoints | ForEach-Object { git update-ref -d $_ }   # 全删
```

删掉以后，那几轮的文件就退不回去了，别的不受影响。

`agentSession.delete` 停下 agent，删掉对话和它的点。那一家自己目录里的对话记录留着，工作区的文件不动。

## 测试

`test/stand-in.mjs` 代替四家 agent 的程序，说它们各自真实的协议，也代替登录和额度，里面的登录信息都是假的。`test/notice.mjs` 是它在房间里照着做的剧本。测试时由 Node 自己禁止后台联网、禁止写测试目录以外的地方，主目录换成测试目录里的一个。里面预先放着这个人自己的 Claude 和 Codex，环境变量会指到的别处也放一份；每次关掉后台都核对，多了、少了、改了一个文件，或者多出一个链接的名字，就不通过。对话和房间那两组只要被禁止过一次就不通过，房间的只放行本机回环；账号那一组只许想联那一家自己的服务器。除了 `node`、`git` 和 Windows 自带的程序，什么都不许启动，PATH 上也只有替身，所以不会碰到本机装着的、已经登录的 agent。登录本来会弹的窗口，测试时不弹。
