# Daoris · 道衍

## 在 Windows 上使用

把整个压缩包解压到新文件夹，双击 `Daoris.exe`。请让它和同目录的文件放在一起，不要直接在压缩包里打开。
这个 x64 包带有 .NET 运行时，窗口由 Microsoft Edge WebView2 运行时显示，多数 Windows 已经带有它。
桌面无需 Node、SDK 或源码。

打开设置，添加你要用的模型服务账号。需要本机程序的服务，请先安装对应程序并登录。
回到新对话，选择伙伴，输入想办的事。可以直接聊天，也可以带上文件或选择项目。

默认数据保存在 `%LOCALAPPDATA%\Daoris-Rebuild`，与程序分开。用过自定义数据位置的话，
启动前要沿用原来的 `DAORIS_HOME`。没有看到旧对话时先检查这个位置。

换版时先退出旧窗口，把新包解压到另一个文件夹。保持原来的数据位置，打开新版 `Daoris.exe`。
本版直接打开格式 47。格式 42 至 46 可以在提示时选择“导入”。道衍会另建目录，保留旧数据。
导入前请留出复制文件的空间。未完成的仓库工作会在相应仓库中新建分支和工作副本。
读完导入结果再打开道衍。请保留新目录中的 `imported.txt`，里面有完整说明，道衍下次启动也用它找到导入的内容。

如需自己指定新位置，也可以关闭道衍，在程序目录运行
`.\daoris-host.exe import "<旧目录>" "<新目录>"`，再将 `DAORIS_HOME` 设为新目录。
确认工作和账号正常后再清理旧程序。旧版本只能看到换版前保留的内容。

### 打不开时

窗口打不开时，道衍会先停止运行，再说明原因。关掉提示就已完全退出，对话和工作仍在数据目录里。

- 双击后什么也没出现：很可能是在压缩包里直接打开，或只取出了 `Daoris.exe`。请先解压整个压缩包。
- 提示缺少文件，或页面没有启动：把完整的压缩包重新解压到新文件夹，从那里打开。页面不启动时道衍会先重试，约一分钟后才提示。
- 提示没有可用的 WebView2 运行时：从[微软网站](https://developer.microsoft.com/microsoft-edge/webview2/)安装后重新打开。
  如果提示里写着 `WEBVIEW2_BROWSER_EXECUTABLE_FOLDER`，请更正或删除这个环境变量。
- 提示 WebView2 没有及时启动：重新启动电脑再打开。

### 在终端里使用

先关闭桌面，在程序目录打开 PowerShell，运行随包的命令行程序。它和桌面使用同一份数据，不需要 WebView2。

```powershell
.\daoris-host.exe serve --seat console
```

输入 `help` 查看命令，`open home` 查看首页，`quit` 退出。退出后再打开桌面。

## Start on Windows

Extract the whole archive into a new folder and open `Daoris.exe` there, not inside the archive. Keep its neighbours in place.
This x64 distribution includes .NET. The Microsoft Edge WebView2 Runtime, which most Windows computers already have, draws the window.
The desktop needs no SDK, Node or checkout.

Add an account in Settings. Install and sign in to your provider's program if the account needs one.
Return to New conversation, choose a companion and ask for what you need. Files and a project are optional.

The default data folder is `%LOCALAPPDATA%\Daoris-Rebuild`. If you set `DAORIS_HOME`, use that same setting when you start.
Check it first if your conversations seem to be gone.

To upgrade, close the old window and unpack into another folder. Keep the same data location and open
the new `Daoris.exe`. This build opens format 47 directly. For formats 42 through 46, choose **Import**
when prompted. Daoris copies your work into a new folder and keeps the original. Allow space for the copy.
Unfinished repository work gets a new branch and working copy in the corresponding repository.
Read the summary before opening Daoris. The full report is in `imported.txt` in the new folder.
Keep that report with the data so the next start can find the imported work automatically.

To choose a different destination, close Daoris, run
`.\daoris-host.exe import "<earlier folder>" "<new folder>"` from the program folder and set
`DAORIS_HOME` to the new folder. Check your work and accounts before removing the old program.
The old version can only see the work you kept from before the upgrade.

### If it does not open

When the window cannot open, Daoris stops first and then tells you why. Once you close that message it has ended. Your conversations
and work stay in the data folder.

- Nothing appears at all: it was probably opened inside the archive, or `Daoris.exe` was taken out alone. Extract the whole archive first.
- A file is missing, or the page did not start: extract the whole archive again into a new folder and open it there. A page that
  does not start is tried again first, so that message takes about a minute.
- There is no WebView2 Runtime it can use: install it from [Microsoft](https://developer.microsoft.com/microsoft-edge/webview2/) and open Daoris again.
  If the message names `WEBVIEW2_BROWSER_EXECUTABLE_FOLDER`, correct or remove that environment variable.
- WebView2 did not start in time: restart the computer and open Daoris again.

### Use it from a terminal

Close the desktop, open PowerShell in the program folder and run the command-line program that came along. It uses the same data
and needs no WebView2.

```powershell
.\daoris-host.exe serve --seat console
```

Type `help` for the commands, `open home` for the first page and `quit` to end. Then the desktop can open again.
