# ![logo](docs/assets/daoris-logo.svg) 道衍（Daoris）

道衍是一个桌面程序：很多家的 AI agent 在这里替一个人干活，也互相协作，做这个人的任何项目。人用平常话说要什么，agent 自己分工、互相检查，只有人才能定的事才来问他。完整的目的在 [docs/purpose.md](docs/purpose.md)。

> **In English.** Daoris is where AI agents from many makers work for one person, and work together, on any of that person's projects
> ([purpose](docs/purpose.md)). It is being rebuilt on Electron and Node and is not usable yet. The earlier C# version is at the tag `archive/dotnet`.

## 现在做到哪

**还不能日常使用。** 道衍正从 C# 改成 Electron 加 Node。现在能打开一个 Electron 窗口，里面是用[组件库](packages/ui/README.md)拼出的一页对话，数据是假的。[后台](apps/host/README.md)能跟各家的 agent 对话，能在几个账号之间接着做，也能让几家的 agent 在一个房间里一起干活、互相问、记住惯例，用真账号只跑过 Claude，还没有和窗口接上。接下来做什么、怎么算做完，见[路线](ROADMAP.md)。

## 构建

需要 Node 26 和 git。目前只在 Windows 上打包，后台第一次打包还要 Visual Studio 的 C++ 工具和 Python。

```sh
npm run refs                           # 取回引用的两个仓库，约 180 MB
npm ci
npm run dev -w @daoris/desktop         # 打开窗口
npm run package -w @daoris/desktop     # 打包成 apps/desktop/dist/win-unpacked/Daoris.exe
npm run typecheck
npm run browser -w @daoris/ui          # 组件库的测试要的浏览器，装一次
npm test
```

维护者提交前运行 `npm run check`。它比 `typecheck` 和 `test` 多查一遍私有名字，要用一份不公开的名单，没有名单就过不了。

## 用了谁的代码

底子引用 [Orca](https://github.com/stablyai/orca) 和 [DeepSeek harness](https://github.com/deepseek-ai/deepseek-harness)，都是 MIT，按锁定的版本以子模块带进来，不复制也不改。[哪个系统用哪一家的](packages/refs/systems.md)有一张表。现有的桌面照着这两家的做法搭，见[桌面的说明](apps/desktop/README.md)。声明在 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

## 文档

- [目的](docs/purpose.md)：道衍为什么做，十一条目标
- [路线](ROADMAP.md)：手上几块，怎么算做完
- [决定](docs/decisions.md)：现在成立的
- [Orca 索引](docs/orca.md)：要做的事，Orca 在哪儿做过
- [归档](docs/archive.md)：旧的 C# 版在标签 `archive/dotnet`，怎么查
- [AGENTS.md](AGENTS.md)：在这个仓库里干活要知道的

道衍用 [MIT 许可](LICENSE)。
