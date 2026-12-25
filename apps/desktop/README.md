# 道衍桌面

Electron 桌面分三块，各在一个目录，用 electron-vite 一份配置构建。

| 目录 | 管什么 |
| --- | --- |
| `src/main` | 主进程：开窗，外部链接交给系统浏览器 |
| `src/preload` | 预加载：页面能碰到的本机能力只有这里列出的几项，页面里叫 `window.daoris` |
| `src/renderer` | 页面：先放[组件库](../../packages/ui/README.md)里“工作中的会话”那个示例，数据都是假的 |

页面用 Electron 的默认设置运行：上下文隔离，进沙箱，没有 Node。

在仓库根目录用 Node 26：

```sh
npm ci
npm run dev -w @daoris/desktop        # 开发，改了页面立即刷新
npm run package -w @daoris/desktop    # 打出 apps/desktop/dist/win-unpacked/Daoris.exe
```

Electron 第一次用时会下载一份，默认放在 `%LOCALAPPDATA%\electron`。想放到别的盘，先设环境变量 `electron_config_cache`。npm 的缓存用 `npm_config_cache`。

做法取自两个 MIT 项目：Orca 和 DeepSeek harness 的桌面版。两家不同的地方取简单的一家。

- **目录用 DeepSeek 的 `apps/` 加 `packages/`。** Orca 把应用放在根目录的 `src/`。这里窗口和后台是两个程序，几个包也各自单独放。
- **构建用 Orca 的 electron-vite。** 一份配置管三块，DeepSeek 为此写了自己的开发和打包脚本。
- **打包两家都用 electron-builder。** 目前只出能直接运行的文件夹，不做安装包、签名和更新。
- **依赖用 npm 工作区。** 两家用 pnpm 的工作区，这个仓库一直用 npm，不为此多装一个程序。
