# USB Inspector · U 盘和移动硬盘占用查询与安全弹出

Windows 提示“设备正在使用中”时，USB Inspector 可以帮你查出哪个程序打开了盘上的哪个文件。你可以定位文件，或切回程序保存并关闭文件，再申请安全弹出设备。

[下载 Windows 64 位免安装版](https://github.com/a15815509346-cloud/USB-Inspector/releases/download/v2.1.1-preview.2/USB-Inspector-2.1.1-preview.2-Windows-x64.zip) · [版本说明](https://github.com/a15815509346-cloud/USB-Inspector/releases/tag/v2.1.1-preview.2) · [使用说明](使用说明.txt)

**2.1.1 预览版**已用测试程序验证占用查询和关闭流程。弹出流程只做过模拟测试，尚未在真实设备上验证。

适用于 64 位 Windows 10 / 11，需要 .NET Framework 4.8。程序申请管理员权限，用来查询文件占用和核对设备。扫描在本机完成，不上传文件路径。

## 怎么用

1. 解压到电脑硬盘，双击 **UsbDriveInspector.exe**。不要从准备弹出的 U 盘上运行。
2. 选好盘符，点击列表中的程序查看文件路径。例如，看到 Word 开着 `E:\周报.docx`，可以双击程序名切回 Word，保存并关闭周报。没有窗口的后台程序无法切换。
3. 等文件复制完成，点 **安全弹出**。**看到 Windows 确认可以安全移除后再拔盘。** 有些系统占用查不到，列表为空也要等系统确认。

## 三个按钮的区别

| 按钮 | 作用 |
| --- | --- |
| **关闭选中** | 请求关闭选中的程序或窗口，设备仍保持连接。 |
| **安全弹出** | 只向 Windows 申请弹出，不主动关闭程序。遇到临时占用时，每隔 2 秒重试一次，最多申请 3 次。 |
| **一键关闭全部占用并弹出** | 先请求关闭检测到的普通程序和相关文件夹窗口，再检查占用并尝试弹出。遇到无响应的程序，会另行询问是否强制结束。 |

强制结束可能让同一程序里其他未保存的文件丢失。同一块移动硬盘上的多个分区会一起弹出，操作前请检查所有盘符。

## 从源码构建

在 Windows 上打开 PowerShell，进入项目目录，使用 .NET Framework 自带的 C# 编译器构建。生成的程序在 `dist\UsbDriveInspector.exe`。

```powershell
.\build.ps1
.\build.ps1 -CheckDiscovery
.\build.ps1 -Test
```

`-CheckDiscovery` 用模拟设备检查盘符、分区合并和插拔。`-Test` 另外启动两个测试进程占用临时文件，只关闭测试进程，弹出操作使用模拟结果。若日志出现 `Restricted device scan`，表示改用了文件共享冲突来测试，无法据此确认系统扫描正常。

要验证窗口能否切到前台，运行 `.\build.ps1 -Test -Interactive`，按提示点“切换到程序”。运行程序时可用 `--drive E:` 预选盘符，这个参数不会自动关闭程序或弹出设备。
