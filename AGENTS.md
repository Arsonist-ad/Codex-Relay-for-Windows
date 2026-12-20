# Codex Relay for Windows · Agent 快速启动

这是简体中文 WinForms 托盘工具。用 64 位 Windows 上的 PowerShell，在仓库根目录执行命令。保持 C# 5 兼容，使用系统自带的 .NET Framework 4.x 编译器，无需还原 NuGet 包。

## 先看现场

```powershell
git status --short --branch
Get-Process -Name CodexQuotaTray -ErrorAction SilentlyContinue | Select-Object Id, Path
```

先读 [README.md](README.md) 了解模式和停止条件。已有托盘时核对路径，避免重复启动。退出托盘会取消当前续作授权。只改文档或跑测试时保留正在运行的实例。

## 启动托盘

已有 `bin\CodexQuotaTray.exe` 且没有运行实例时，直接执行下面的启动命令。首次使用或源码有改动时，先确认旧托盘已退出，再运行 `.\build.ps1`。脚本会先编译并运行模拟测试，通过后生成 EXE，不会自动启动。

```powershell
Start-Process -FilePath .\bin\CodexQuotaTray.exe
Get-Process -Name CodexQuotaTray | Select-Object Id, Path
```

正常启动后只有一个进程，操作入口在系统托盘的两个额度图标上。实际查询额度需要已登录的 Codex 桌面版。续作还需要本机 CLI 支持 `codex queue`，可用 `codex queue --help` 检查。

## 托盘运行时测试最新源码

以下命令只重编测试程序，不覆盖正在运行的托盘。默认使用模拟日志，不发送真实消息。改动菜单、窗口或 DPI 适配时，可在运行前设置 `$env:RELAY_TEST_SCREENS='1'`，额外显示并检查虚构会话窗口。保持 `RELAY_CHECK_LOCAL` 未设置，避免读取真实会话列表。

```powershell
$cc = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
New-Item -ItemType Directory -Force -Path bin | Out-Null
& $cc /nologo /codepage:65001 /r:System.Web.Extensions.dll /out:bin\Probe.exe /main:Runner src\QuotaTray.cs src\Resume.cs src\Material.cs src\MaterialControls.cs src\AssemblyInfo.cs tests\Test.cs
if ($LASTEXITCODE) { throw 'Test compilation failed' }
Push-Location bin
try {
    .\Probe.exe
    if ($LASTEXITCODE) { throw 'Tests failed' }
} finally { Pop-Location }
```

确认退出码为 0、没有 `FAIL`。测试生成的预览图留在 `bin\`。若增删源文件，同步更新 `build.ps1` 和上面的编译命令。

## 代码入口

| 文件 | 职责 |
| --- | --- |
| `src/QuotaTray.cs` | 进程互斥、托盘图标、额度查询和定时轮询 |
| `src/Resume.cs` | 会话筛选、回执识别、截止时间、额度保护与队列提交 |
| `src/Material.cs` | M3 菜单、项目和会话选择、三种续作模式及设置窗口 |
| `src/MaterialControls.cs` | 自绘 M3 控件：项目下拉、会话列表、日期、数字步进、保留额度滑杆 |
| `src/AssemblyInfo.cs` | 程序集标题与版本信息 |
| `tests/Test.cs` | 模拟日志、调度与双屏回归测试 |

## 真实会话与提交边界

- 仅在用户明确授权的目标会话和范围内实测。测试发送会消耗额度，优先使用专用测试会话。不要为了跑通测试修改用户的默认保护线。
- 队列提交成功只说明消息已入队。核对对应会话、回合、用户消息回执和完成事件。回执不明时停止，不重复补发。
- 截止或取消只阻止后续发送，不中断已经提交的任务。定时模式和限额模式的重置行为不同，修改时分别验证。
- 不提交 `bin/`、`local/`、`HANDOFF.md`、凭据、真实日志或额度报告。提交前检查 `git diff --cached`。
