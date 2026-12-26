# 道衍后台

道衍唯一的后台：一个普通的 Node 进程，没有窗口。agent、会话、许可这些都[引用](../../packages/refs/README.md) Orca 和 DeepSeek harness 的实现，在这个进程里运行；Orca 的 `orcad` 和 DeepSeek harness 的 Host 都不启动。[内核和角色系统](../../packages/character/README.md)也在这里运行，几家的 agent 在房间里一起干活。

```sh
npm run build -w @daoris/host     # 打包到 apps/host/dist
npm test -w @daoris/host          # 打包，再测打包好的那份
node apps/host/dist/main.js --data <放数据的目录，写绝对路径>
```

在 Windows 上第一次打包要编一个原生模块，需要 Visual Studio 的 C++ 工具和 Python。编好会留着，Orca 的补丁变了才重编。

## 怎么和它说话

标准输入输出上走 JSON-RPC，一行一条。它准备好时发来 `ready`；输入一关，或者输出没有人收了，它就停下 agent，自己退出。

| 方法 | 参数 | 做什么 |
| --- | --- | --- |
| `agentSession.create` | `agent`、`workspace`，可省的 `permission`、`account` | 开一个会话 |
| `agentSession.send` | `sessionId`、`text` | 发一句话 |
| `agentSession.subscribe`、`unsubscribe` | `sessionId` | 开始或停止收 `agentSession.event`：回答、问话、一轮的开始和结束。`mayChange` 和 `commands` 说的是眼下所有没答的许可询问，见下面 |
| `agentSession.respondToApproval`、`respondToQuestion` | `sessionId`、`itemId`、`expectedRevision` 和答复 | 答复它的许可询问，或者它提的选择题 |
| `agentSession.cancel` | `sessionId` | 中途停下 |
| `agentSession.history`、`list` | `sessionId`，可省的 `limit`；无 | 看以前的内容，不写 `limit` 时是最近 40 条；列出会话 |

名字和 Orca 的一样。

上一句没答完就又发的话先排着，照 Orca 的做法。它不在 `items` 里，在事件和 `history` 的 `queuedMessages` 里：每次都是整张单子，没变就不带。窗口要把排着的显示出来，因为 agent 被停下或者后台重开以后它还排着，人再说一句新的，新的会先送到，排着的随后才送。

## 房间

伙伴、职责、项目和房间都用编号指。`add` 返回 `{ id }`，`change` 只写要改的那几项。

| 方法 | 参数 | 做什么 |
| --- | --- | --- |
| `companion.add`、`change` | `name`、`nature`（性子） | 建一位伙伴 |
| `role.add`、`change` | `name`、`work`（活是什么）、`maker`（哪家 agent，和上面的 `agent` 一样），可省的 `permissions`（和上面的 `permission` 一样）、`askFirst`（要许可时先问哪位伙伴） | 建一个职责 |
| `project.add`、`change` | `name`，可省的 `rules`、`folder`（绝对路径）、`roles`、`companions`（`[{ companion, role }]`，常来的伙伴）、`memory` | 建一个项目 |
| `cast.list` | 无 | 列出人的编号，和所有伙伴、职责、项目、房间 |
| `room.open` | 可省的 `name`、`project`、`seats`（`[{ companion, role }]`） | 开房间，返回 `{ id, seats }`。不写 `seats` 就请项目常来的伙伴 |
| `room.bring` | `room`、`companion`，可省的 `role` | 请一位进来，已经在的换职责 |
| `room.read` | `room` | 在座的几位，和说过的话 |
| `room.say` | `room`、`text`，可省的 `to`（座位编号的列表） | 人说话。不写 `to`，在座的都答。对方正干着活，话就插进它这一轮，怎么插由 Orca 照各家的做法定 |
| `room.stop` | `seat` | 停下这一位，别人不受影响。在这之前说的、它还没拿到的话不会接着送，下次跟它说话时一起带上 |
| `person.waiting` | 无 | 等人决定的事。`notes` 是先问过的同事怎么说 |
| `person.answer` | `question`（那件事的 `seq`），加 `choice` 或 `text` | 人的决定。要许可时只写 `text` 算拒绝，话会带给支持的 agent |
| `memory.history` | `companion` 或 `project` | 记过的每一条：谁记的、听谁说的、从哪天起、被哪条换掉 |

后台自己会说三件事：`room.said`（有人说完了一段，`re` 是答的哪一条，人自己的话不重复说。`text` 为空是做完了但没写字；`failed`、`stopped` 表示没做完；停下时 `unheard` 列出它还没拿到的话的 `seq`）、`room.writing`（某一位写到哪了，每次给全文）、`person.waiting`（等人决定的事变了，每次给整张单子）。

每一位在自己的会话里干活，编号是座位的 `session`，agent 拿到第一句话以后才有。要看它用了哪些工具，用上面的 `agentSession.subscribe` 和 `history`。

- **话。** 人的每句话都会在房间里得到答复，失败和停下也会说出来。连着说的话一批一批送，前一批到了才送下一批。对方正在答同事时，人的话等它答完再送。没送到 agent 手里的，下次连同新的话一起送。
- **工具。** 每一位多两样 MCP 工具：`ask_colleague` 问在座的同事，`remember` 记住一件事。它们由后台在本机回环地址上提供，agent 问能不能用时后台直接答应，不问人。Claude 的询问写着工具的全名，照它认；别家的看同一轮里正在进行的那次调用，名字和参数都对得上才算。分不清时照常问人，别的服务里同名的工具也一样。同事 45 秒内没答完，agent 用原话再问一次就接着等，不会问成两件事。
- **许可。** 职责写了 `askFirst`，就先问那位同事。同事只能批这一次，长期有效的和标了只有人能答的都到人这里。
- **卡住。** 被问的同事 10 分钟没有动静，也没有命令在跑，问题就转给人。
- **还做不到的。** 职责里写 `model` 会直接报错，会话还不能指定模型。项目的 `rules`、伙伴的 `nature` 改了，从下一个会话起算；职责一改就换新会话，说过的话都带过去。

### 记忆

用 [lyntai](https://github.com/JiarongGu/lyntai) 存在 `memory.db` 里。伙伴的那份跟着伙伴走，只有它自己找得到。项目的那份由 `memory` 决定：

| `memory` | 存在哪 |
| --- | --- |
| `daoris`，不写也是它 | 这台电脑上，在这个项目里干活的都找得到 |
| `none` | 不存 |
| `documents` | agent 直接读写项目目录里的 `AGENTS.md` 和 `docs`，跟着 git 走。目录要是一个 git 仓库 |

记的时候如果和现有的某条相近，工具会先列出来，由说话的 agent 说明是换掉还是并存。换掉的留作历史。没有接向量模型，所以只按字词找，标成“每次都要”的惯例不用找，每一轮都带上，一条不漏。这样的惯例伙伴和项目各最多 200 条、共 8000 字，再多就不收，由 agent 告诉人，合并几条或换掉旧的才能再记。

## 许可

`permission` 是 `ask`（每次都问）、`accept-edits`、`auto` 或 `full-access`（完全放行），各家 agent 支持其中几种，给了它没有的就报错，并说出它有哪几种。不写就是 `ask`。Pi 和 Auggie 从来不问，所以只能写明 `full-access` 才开得了。

- **每次都问**：`commands` 里是每个询问的整条命令，`mayChange` 列出可能改动东西的，人可以拒绝。只有看得出问的是哪一次调用、而且那次调用只是读，才不列进 `mayChange`，其余一律列上。道衍不会另外提醒命令里的变量是空的。
  - 询问本身不一定写着命令：Grok、OpenCode 这类只给一个标题，Claude 的超过 4000 字符会截断。这时命令取自同一轮里没结束的那次工具调用；同时有几次、分不清是哪一次时，`commands` 里就没有它。
- **完全放行**：道衍这边什么都不拦。目录变量为空的删除命令，例如 `rm -rf "$BUILD_DIR"/*`，会照样执行。

## 数据和进程

所有东西都写在 `--data` 指的目录里，临时文件也是：内核的记录在 `daoris.db`，记忆在 `memory.db`，没有目录的项目在 `rooms/<编号>` 里干活。没有指定账号目录时，agent 在 `accounts/<名字>` 里登录，不碰本机已有的登录。`account` 可以另指一个，要写绝对路径。OpenCode 例外：它的两个名字共用 `accounts/opencode`，不能另指；它自己的设置文件仍然读本机的。`host.json` 里的 `commands` 可以指定某家 agent 用哪个程序启动。

一个目录只许一个后台：第二个会说出谁在用，以退出码 3 结束。前一个被强行结束的，后来的可以直接接手。

平时只有这一个进程。每个开着的会话多一个 agent 的进程；列模型、存回退点时会临时起几个很快结束的。没有守护进程。在 Windows 上，后台一结束，它启动的程序也跟着结束，被强行结束时也一样。

强行结束后再打开，会话都在。没答完的那一轮标成 `interrupted`，没答复的询问作废，并有一句话说明停在哪。Claude 和 Codex 已经写出来的都留着；Grok、OpenCode 这类走 ACP 的，正在写的那一段只留到上一次存盘的地方，可能丢掉大半。正常关掉时哪家都不丢。它不会自己重做，等人再说一句才接着往下。房间里的不用等：没做完的那一轮会用原来的会话接着做，强行结束前没答的问题还在 `person.waiting` 里。人刚答完、答复可能还没到 agent 手里就被强行结束的，会再问一次。

## 回退点

每一轮开始前，Orca 把工作区的样子存进项目自己的 git 仓库，为的是能退回那一轮之前。现在只存，退回去的动作还没有接出来。存成 `refs/orca/checkpoints/<会话>/turn-<轮>` 这样的引用，两段都是哈希，`<会话>` 是会话号的 SHA-256 的前 24 位。不动分支、暂存区和文件，平常的 `git push` 也不会推出去。不是 git 仓库的目录不存。

每个会话留最近的 30 个，再多就删最旧的。道衍还没有删除会话的动作，所以不再用的会话，它的回退点要自己删。

```powershell
git for-each-ref refs/orca/checkpoints        # 看有哪些。git log --all 里也看得见
git update-ref -d <引用的全名>                 # 删一个
node -p "require('crypto').createHash('sha256').update('<会话号>').digest('hex').slice(0, 24)"   # 某个会话的 <会话> 那一段
git for-each-ref --format='%(refname)' refs/orca/checkpoints | ForEach-Object { git update-ref -d $_ }   # 全删
```

删掉以后，那几轮就退不回去了，别的不受影响。

## 测试

`test/stand-in.mjs` 代替四家 agent 的程序，说它们各自真实的协议。`test/notice.mjs` 是它在房间里照着做的剧本。测试时由 Node 自己禁止后台联网、禁止写测试目录以外的地方，房间的测试只放行本机回环，被禁止过一次测试就不通过；除了 `node`、`git` 和 Windows 自带的程序，什么都不许启动，所以不会碰到本机装着的、已经登录的 agent。
