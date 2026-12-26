# 道衍桌面

这个人用的窗口。它只管显示和转达，活都在[后台](../host/README.md)里干。样子和走法照旧版的窗口（[在归档的哪里](../../docs/archive.md)），每个部件都来自[组件库](../../packages/ui/README.md)：少了什么就在组件库里补，不在这里另画。

| 目录 | 管什么 |
| --- | --- |
| `src/main` | 主进程：开窗，启动后台并看着它，外部链接交给系统浏览器 |
| `src/preload` | 预加载：页面能碰到的本机能力只有 [`src/bridge.ts`](src/bridge.ts) 列出的几项，页面里叫 `window.daoris` |
| `src/renderer/src/core` | 页面的数据：后台说过什么（`store.ts`），一间房怎么变成一段对话（`talk.ts`），做出了什么文件（`results.ts`），这个窗口自己记住的（`kept.ts`），窗口自己的话（`words.ts`，中英文各一份） |
| `src/renderer/src/places` | 去得了的地方：开始页、对话、待办、成员、设置 |
| `src/renderer/src/parts` | 几处共用的：左栏、对话旁边、等人决定的卡片、挑伙伴和角色 |

`window.css` 只写东西摆在哪里。颜色、字、按钮长什么样都在组件库。

在仓库根目录用 Node 26：

```sh
npm ci
npm run dev -w @daoris/desktop        # 开发，改了页面立即刷新
npm run package -w @daoris/desktop    # 打出 apps/desktop/dist/win-unpacked/Daoris.exe
npm test -w @daoris/desktop           # 一间房怎么拼成一段对话
```

前两条都先打包后台，第一次要编两个原生模块，见后台的说明。Electron 第一次用时会下载一份，默认放在 `%LOCALAPPDATA%\electron`。想放到别的盘，先设环境变量 `electron_config_cache`。npm 的缓存用 `npm_config_cache`。

## 数据放在哪

默认在 `%APPDATA%\Daoris`，开发时是 `%APPDATA%\Daoris Dev`。`Daoris.exe --data=<目录>` 换到别处。后台的在里面的 `host`，登录信息也在那里，这个目录不要给别人。草稿、读到哪、收起了哪几组这些只属于窗口的，由 Electron 存在同一个目录里。

一个数据目录只开一个窗口，再开一次就是把已经开着的那个叫到前面。

## 窗口和后台

- 主进程用 [`src/main/host.ts`](src/main/host.ts) 启动后台，两边在标准输入输出上走 JSON-RPC。页面调用的名字、参数和答复的类型直接取自后台的 [`actions.ts`](../host/src/actions.ts)，没有第二份。
- 关窗时合上后台的输入，等它存好退出，最多 20 秒。正在做的事下次打开接着做。
- 后台自己没了，页面说出它最后说了什么，并能重新启动它。
- 后台要 Node 26，Electron 自带的旧一些，所以打包时把打包用的那个 `node.exe` 和它的许可放进 `resources/host`，用窗口的电脑上不用装 Node。

页面用 Electron 的默认设置运行：上下文隔离，进沙箱，没有 Node。

## 一间房怎么变成一段对话

后台有两份记录：房间里说过的话，和每一位自己的会话里做过的事。页面以房间的为主，把会话里的步骤插到对应的那一轮：人的话、谁问了谁、答复了什么来自房间，中间运行了什么、改了哪些文件来自会话。会话只留最近的一段，更早的就只有房间里的话。

agent 写出来的文件从它的步骤里认出来，列在“产物与文件”。打开时读的是文件现在的样子：Markdown、Word、Excel、PDF、图片和文字直接在窗口里看，Word、Excel、PDF 只取文字和表格，版式不还原。别的用它自己的程序打开。会被系统直接运行的，例如 `.exe`、`.bat`、`.ps1`，只在文件夹里指给人看。

没有指定交给谁时，由第一个角色来做，它“要许可时先问”的那位也在座。还没有建过角色，第一次说话会建两个：主笔做，审阅检查，有两家账号就各用一家。它们和自己建的角色一样，在设置里改。

## 做法取自谁

两个 MIT 项目的桌面版，Orca 和 DeepSeek harness。两家不同的地方取简单的一家。

- **后台由主进程带着，走标准输入输出，一次只启动一个，页面看得到它在哪一步：DeepSeek。** 两家都让 Electron 自己当 Node 来跑后台，这里不行，因为它的版本不够新。
- **目录用 DeepSeek 的 `apps/` 加 `packages/`。** Orca 把应用放在根目录的 `src/`。
- **构建用 Orca 的 electron-vite。** 一份配置管三块，DeepSeek 为此写了自己的开发和打包脚本。
- **打包两家都用 electron-builder。** 目前只出能直接运行的文件夹，不做安装包、签名和更新。
- **读懂工具调用用 Orca 的。** 各家的工具叫什么、改了哪几行，由 `@daoris/refs/orca-tools` 说。
- **依赖用 npm 工作区。** 两家用 pnpm 的工作区，这个仓库一直用 npm，不为此多装一个程序。
