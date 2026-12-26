# 每个系统用哪一家的

核对的版本：Orca `d86394e`，DeepSeek harness `e018ed8`。

“把握”一栏说的是核实到哪一步：

- **在用**：已经引用，`apps/host` 的测试在跑，或者窗口里在用。
- **能打包**：入口真的打包过一遍，量过大小，确认没有牵进 `electron`；还没有运行。
- **读过**：只看了源码。

Orca 的入口都在 `refs/orca/src/main/` 下，DeepSeek harness 的都在 `refs/deepseek-harness/` 下。

## 用 Orca 的

| 系统 | 入口 | 为什么选它，两家差在哪 | 把握 |
| --- | --- | --- | --- |
| 接各家 agent | `runtime/agent-session/installation/structured-agent-session-runtime.ts` | 26 种 agent 同一套动作，能边写边出、能问人、能停、能接着聊。DeepSeek harness 也有 ACP、Claude、Codex 三个客户端，但只跑一次就结束，许可由写死的规则回答，不问人 | 在用 |
| 会话和历史 | 同上 | 随会话主机一起来，存在 SQLite 里。DeepSeek harness 的存法绑在它自己的事件格式上 | 在用 |
| 命令解析 | `../shared/agent-session/requests/tool-call-side-effects.ts` | 手写的，能认出只读命令，看不透的都算可能改动。DeepSeek harness 没有解析命令的产品代码 | 在用 |
| 许可和问话 | 随会话主机；各家的模式在 `../shared/agent-launch/permissions/` | 每家 agent 自己的许可模式都对上了。DeepSeek harness 的许可服务只认它自己的会话 | 在用 |
| 退回 | 随会话主机；存点在 `native-chat/checkpoints/` | 每轮开始前用 git 存一个点，写在项目仓库的 `refs/orca/checkpoints` 下，退回时对话和文件可以分开退。它退之前只问文件退不退，不说会动哪些，这一步是道衍加的：用它存点的函数把现在也存一份，两份一比。DeepSeek harness 里没找到 | 在用 |
| 删除对话 | `native-chat/chat-deletion/orca-chat-delete.ts` | 停下 agent，记录、文件和回退点一起删。它按 Orca 有标签页和 bot 来写，道衍告诉它一个都没有 | 在用 |
| 账号 | `orcad/account-launch/orcad-account-services.ts` | Claude 和 Codex 的多账号、登录、切换、各自的目录、共用对话记录，按 Orca 自己不带窗口的那套来装。DeepSeek harness 只有 DeepSeek 自己的账号 | 在用 |
| 额度 | `rate-limits/service/rate-limit-service.ts` | 用账号去各家查还剩多少、什么时候恢复，正在用的约 15 分钟一次。它还会查别的十几家，道衍只开这两家。DeepSeek harness 没有 | 在用 |
| 用完了换账号、等恢复 | `runtime/agent-session/installation/automatic-switch-host-adapters.ts`、`runtime/agent-session/installation/usage-limit-account-usage.ts` | 照人排的先后换，同一段对话接着做；都用完就等到恢复，后台重开也还在等。DeepSeek harness 没有 | 在用 |
| 用量统计 | `claude-usage/store.ts` | 从本机的对话记录里算用了多少 | 能打包 |
| 工作区和 git | `git/worktrees/creation/worktree-add.ts`、`git/worktrees/removal/worktree-removal.ts`、`git/source-control/` | 直接调用的函数，删工作树前另有 `workspaces/removal/worktree-removal-safety.ts` 把关。DeepSeek harness 的要先备好六个 Cordis 服务 | 能打包 |
| 终端 | `providers/local-pty/local-pty-provider.ts` | 能在我们的进程里直接跑，不必起守护进程，代价是后台重启后终端不在了。DeepSeek harness 的也用 `node-pty`，但要 Cordis | 能打包 |
| 设置 | `persistence/profile-state/startup/profile-state-startup-authority.ts` | 账号、先后和谁用完了都存在它的设置里，所以带上它，放在数据目录的 `state/settings.db`。道衍自己的设置另放 | 在用 |
| 给会话带 MCP 工具 | `mcp-servers/session-mcp-tools.ts` | 会话主机留了接口给它，地址和口令按各家的写法交过去。DeepSeek harness 的只给它自己的 agent 用。人自己的 MCP 服务名单还没接 | 在用 |
| 一轮的答复 | `../shared/structured-agent-session-send-turn.ts`、`../shared/agent-session/requests/structured-agent-session-turn-reply.ts` | 说得出哪句话由哪一轮答的、最后说了什么。中途插话各家做法不同，也由会话主机处理 | 在用 |
| 有哪些模型 | `native-chat/agent-model-catalog/`，随会话主机 | 启动各家的程序去问，记住答案，按账号和目录分开。`listed-model-match.ts` 认得人写的简称。DeepSeek harness 列的是它自己的 agent 能调用的，不问别家的 | 在用 |
| 收回排着的话 | `native-chat/agent-session-wire/delivery/structured-agent-session-queued-stop.ts` | 停下、失败或重启后还排着的，由道衍收回来再说，免得说两遍。没有别的收回办法 | 在用 |
| 技能 | `skills/discovery/skill-native-discovery.ts` | 认得各家的技能目录 | 能打包 |
| 定时 | `automations/automation-service.ts` | 到点能开一个会话。DeepSeek harness 的要先备好四个 Cordis 服务 | 能打包 |
| 搜索对话 | `ai-vault-search/session-search-in-process-service.ts` | 能搜各家 agent 留下的对话。DeepSeek harness 的搜索还在实验，是给 agent 用的工具 | 能打包 |
| 给对话起名字 | `runtime/agent-session/naming/structured-chat-naming-runtime.ts` | 照会话的账号另外启动一次那一家的程序，只为起名。只有不会在自己的历史里留下记录的几家这么做，别家用第一句话。何时起、记在哪，Orca 按它的标签页来，道衍按房间来，所以只用“起”这一步 | 在用 |
| 换模型、力度、许可 | 随会话主机 | 会话开着就能换，不用重开。DeepSeek harness 的只管它自己的 agent | 在用 |
| 上下文用了多少 | 随会话主机 | 各家报多少就有多少，Claude 有分项 | 在用 |
| 后台的命令、派出去的下手 | 随会话主机；记在 `agent-hooks/server/agent-hook-server.ts` | 记的这一处是它收各家钩子的服务，这里只用来记，不启动，也不监听端口 | 在用 |
| 读懂工具调用 | `../shared/native-chat/tools/`、`../shared/native-chat/input/task-lists/` | 各家给工具起的名字归成几类，从参数和结果里认出改了哪几行，和它自己列的步骤。都是不碰 Node 的函数，窗口的页面直接用。DeepSeek harness 的只认它自己的工具 | 在用 |
| 读一个文件 | `filesystem/local-file-io/local-regular-file-read.ts` | 只打开真的文件，读到上限就停。认 Word、Excel、PDF 用道衍自己的 `packages/documents` | 在用 |
| 看着文件变、搜文件 | `ipc/filesystem/watcher-process/parcel-watcher-process.ts`、`ripgrep/bundled-ripgrep-text-search.ts` | 看文件会另起一个进程；搜文件要带上 `rg` 程序 | 能打包 |
| 附件 | 随会话主机；存在 `native-chat/agent-session-attachments/` | 每份一个目录，agent 可以读。它按会话清理没人用的，道衍的房间一直要显示，所以都留着 | 在用 |
| 飞书、Telegram | `lark/lark-host-service.ts`、`telegram/telegram-host-service.ts` | 直接连对方。Orca 的 Slack、Linear、GitHub 要经过它自己的云，不用 | 能打包 |
| SSH、WSL | `ssh/connection/ssh-connection-manager.ts` | 远端要装它的服务端，等真要用时再定 | 能打包 |
| 语音 | `speech/stt-service.ts` | 会下载模型，另起一个进程 | 能打包 |
| 浏览器、电脑操作 | `orcad/browser-providers/orcad-browser-provider.ts`、`computer/computer-provider-lifecycle.ts` | 都要另起进程。DeepSeek harness 有好几种接法，都要 Cordis | 能打包 |
| 一个目录只许一个后台 | `orcad/instance-lock/orcad-instance-lock.ts` | 前一个被强行结束的，后来的可以接手。DeepSeek harness 只管窗口不重复打开 | 在用 |
| 后台结束时带走它启动的程序 | `windows/windows-host-job.ts` | 用 Windows 的作业对象，被强行结束时也有效。一次管住整个后台。DeepSeek harness 的是给每个子程序单独建一个，要多带一个原生包 | 在用 |

## 用 DeepSeek harness 的

| 系统 | 入口 | 为什么选它，两家差在哪 | 把握 |
| --- | --- | --- | --- |
| 窗口和后台说话 | `packages/sdk/protocol/src/transport.ts` | 一个类，没有依赖，走标准输入输出。Orca 的那套连着整个 runtime | 在用 |
| 语言服务（LSP） | `packages/lsp/lsp-stdio/src/instance.ts` | Orca 没有 | 能打包 |
| Office 文档 | `packages/document/office-kit/src/index.ts` | Orca 没有。要 Cordis | 能打包 |
| 取网页 | `packages/web/web-fetch-http/src/provider.ts` | Orca 没有单独的。构造时不要 Cordis | 能打包 |
| QQ | `vendor/im/adapter-qq` | Orca 没有。要 Cordis | 读过 |
| 企业微信、钉钉 | `packages/connector/wecom`、`packages/connector/dingtalk` | 装官方的命令行程序，再配上技能，不是聊天接入。Orca 没有 | 读过 |

## 两家都不合适

| 系统 | 为什么 | 怎么办 |
| --- | --- | --- |
| Electron 外壳 | 两家的主进程都和自己的整个产品连在一起 | 留在 `apps/desktop`，只学做法 |
| 给 agent 用的 MCP 服务端 | Orca 的只转给别的服务，DeepSeek harness 的要 Cordis | 用官方的 `@modelcontextprotocol/sdk`，和 Orca 同一版 |
| 插件 | Orca 的牵进 128 万行，还要 `electron`；DeepSeek harness 的就是 Cordis | 等真要用时再定 |
| 自动更新 | 两家都连自己的服务器 | 不带 |
| 沙箱 | Orca 没有。DeepSeek harness 的 `packages/sandbox/sandbox-windows-acl` 里起不来 `node` 和 PowerShell，见下文 | 不接 |
| 检查命令里的变量是不是空的 | 两家都没有 | 不另写。许可默认每次都问 |

## 目录变量为空的删除命令，两家拦不拦得住

用来试的是 `rm -rf "$BUILD_DIR"/*`，变量是空的，于是从根目录删起。

| | 结果 |
| --- | --- |
| Orca，每次都问 | 不会自己拦。整条命令原样给人看，标出“可能改动”，人可以拒绝。不会提醒变量是空的 |
| Orca，完全放行 | **拦不住**，直接过去 |
| DeepSeek harness，看命令 | 没有这种检查 |
| DeepSeek harness 沙箱，目标在工作区外 | **拦住了**：Windows 报“拒绝访问”，文件还在 |
| DeepSeek harness 沙箱，目标在工作区里 | **拦不住**，照样删光 |

前两行由 `apps/host/test/permission.test.ts` 一直看着，测试里不执行删除。沙箱只在临时目录里试过一次，不接：`node`、PowerShell 和 Git 自带的工具在它里面都起不来，agent 没法干活；它还会改项目目录的访问权限，而且不会改回来。

## 不带 Cordis

DeepSeek harness 的包架在它的插件框架 Cordis 上。道衍的后台里不启动它，只拿不需要它就能用的部分。

Cordis 本身很小，16 个文件、4,000 行。贵的是它的规矩：一个包开工前，要别的包先把服务摆好。定时任务要 agent、会话、存储和会话存盘四样，工作树要六样。引用一个，就得把它的会话那一套也搬进来，和 Orca 的会话主机并排跑，同一件事两个主人。

QQ 和 Office 只有它有，真要做的时候再单独看那一样。
