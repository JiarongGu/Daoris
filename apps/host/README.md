# 道衍后台

道衍唯一的后台：一个普通的 Node 进程，没有窗口。agent、会话、许可这些都[引用](../../packages/refs/README.md) Orca 和 DeepSeek harness 的实现，在这个进程里运行；Orca 的 `orcad` 和 DeepSeek harness 的 Host 都不启动。

```sh
npm run build -w @daoris/host     # 打包到 apps/host/dist
npm test -w @daoris/host          # 打包，再测打包好的那份
node apps/host/dist/main.js --data <放数据的目录，写绝对路径>
```

在 Windows 上第一次打包要编一个原生模块，需要 Visual Studio 的 C++ 工具和 Python。编好会留着，Orca 的补丁变了才重编。

## 怎么和它说话

标准输入输出上走 JSON-RPC，一行一条。它准备好时发来 `ready`；输入一关，它就停下 agent，自己退出。

| 方法 | 参数 | 做什么 |
| --- | --- | --- |
| `agentSession.create` | `agent`、`workspace`，可省的 `permission`、`account` | 开一个会话 |
| `agentSession.send` | `sessionId`、`text` | 发一句话 |
| `agentSession.subscribe`、`unsubscribe` | `sessionId` | 开始或停止收 `agentSession.event`：回答、问话、一轮的开始和结束。`mayChange` 列出哪些问话问的是可能改动东西的命令 |
| `agentSession.respondToApproval`、`respondToQuestion` | `sessionId`、`itemId`、`expectedRevision` 和答复 | 答复它的许可询问，或者它提的选择题 |
| `agentSession.cancel` | `sessionId` | 中途停下 |
| `agentSession.history`、`list` | `sessionId`；无 | 看以前的内容；列出会话 |

名字和 Orca 的一样。

## 许可

`permission` 是 `ask`（每次都问）、`accept-edits`、`auto` 或 `full-access`（完全放行），各家 agent 支持其中几种。不写就是 `ask`。Pi 和 Auggie 从来不问，所以只能写明 `full-access` 才开得了。

- **每次都问**：整条命令原样给人看，可能改动东西的标出来，人可以拒绝。道衍不会另外提醒命令里的变量是空的。
- **完全放行**：道衍这边什么都不拦。目录变量为空的删除命令，例如 `rm -rf "$BUILD_DIR"/*`，会照样执行。

## 数据和进程

所有东西都写在 `--data` 指的目录里，临时文件也是。没有指定账号目录时，agent 在 `accounts/<名字>` 里登录，不碰本机已有的登录。`host.json` 里的 `commands` 可以指定某家 agent 用哪个程序启动。

一个目录只许一个后台：第二个会说出谁在用，以退出码 3 结束。前一个被强行结束的，后来的可以直接接手。

平时只有这一个进程。每个开着的会话多一个 agent 的进程；列模型、存回退点时会临时起几个很快结束的。没有守护进程。在 Windows 上，后台一结束，它启动的程序也跟着结束，被强行结束时也一样。

强行结束后再打开，会话都在。没答完的那一轮标成 `interrupted`，已经写出来的留着，没答复的询问作废，并有一句话说明停在哪。它不会自己重做，等人再说一句才接着往下。

## 回退点

每一轮开始前，Orca 把工作区的样子存进项目自己的 git 仓库，为的是能退回那一轮之前。现在只存，退回去的动作还没有接出来。存成 `refs/orca/checkpoints/<会话>/turn-<轮>` 这样的引用，不动分支、暂存区和文件，平常的 `git push` 也不会推出去。不是 git 仓库的目录不存。

每个会话留最近的 30 个，再多就删最旧的。道衍还没有删除会话的动作，所以不再用的会话，它的回退点要自己删。

```powershell
git for-each-ref refs/orca/checkpoints        # 看有哪些。git log --all 里也看得见
git update-ref -d <引用的全名>                 # 删一个
git for-each-ref --format='%(refname)' refs/orca/checkpoints | ForEach-Object { git update-ref -d $_ }   # 全删
```

删掉以后，那几轮就退不回去了，别的不受影响。

## 测试

`test/stand-in.mjs` 代替四家 agent 的程序，说它们各自真实的协议。测试时由 Node 自己禁止后台联网、禁止写测试目录以外的地方，被禁止过一次测试就不通过；除了 `node`、`git` 和 Windows 自带的程序，什么都不许启动，所以不会碰到本机装着的、已经登录的 agent。
