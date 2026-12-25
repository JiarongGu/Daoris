# Daoris · 道衍

## 在 Windows 上使用

把整个压缩包解压到新文件夹，双击 `Daoris.exe`。请让它和同目录的文件放在一起。
这个 x64 包带有 .NET 运行时，需要 Windows 的 WebView2 运行时。桌面无需 Node、SDK 或源码。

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

## Start on Windows

Extract the whole archive into a new folder and open `Daoris.exe`. Keep its neighbours in place.
This x64 distribution includes .NET and uses the Windows WebView2 Runtime. The desktop needs no SDK, Node or checkout.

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
