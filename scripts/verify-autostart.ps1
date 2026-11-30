# 诊断「开机自启」是否设置成功，并在失败时打印 schtasks 的原始报错。
# 直接运行即可（脚本会自己请求管理员权限）：
#   pwsh -File .\scripts\verify-autostart.ps1
#
# 自启方式：任务计划 \easytierGame\auto start，登录时触发（ONLOGON）、最高权限。

param(
    [string]$Exe = ''
)

$ErrorActionPreference = 'Continue'
$taskPath = '\easytierGame\auto start'

# ---- 自动提权 ----
$id = [Security.Principal.WindowsIdentity]::GetCurrent()
$isAdmin = (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    Write-Host '需要管理员权限，正在提权...' -ForegroundColor Yellow
    $argList = @('-NoExit', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath)
    if ($Exe) { $argList += @('-Exe', $Exe) }
    Start-Process -FilePath (Get-Process -Id $PID).Path -ArgumentList $argList -Verb RunAs
    exit
}

if (-not $Exe) {
    foreach ($c in @(
        '..\publish-avalonia',
        '..\src\EasytierGame.Avalonia\bin\Debug\net8.0-windows'
    )) {
        $dir = Resolve-Path (Join-Path $PSScriptRoot $c) -ErrorAction SilentlyContinue
        if ($dir) {
            $candidate = Join-Path $dir 'easytier-game.exe'
            if (Test-Path $candidate) { $Exe = $candidate; break }
        }
    }
}

Write-Host "已提权   : $($id.Name)" -ForegroundColor Green
Write-Host "目标 exe : $Exe"
if (-not $Exe -or -not (Test-Path $Exe)) {
    Write-Host '找不到 easytier-game.exe，请用 -Exe 指定路径' -ForegroundColor Red
    Read-Host '回车退出'; exit 1
}
Write-Host ''

# ---- 1) 查询现状 ----
Write-Host '=== 1) 当前任务状态 ===' -ForegroundColor Cyan
$q = schtasks /Query /TN $taskPath /V /FO LIST 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) {
    Write-Host '尚未创建任务（开机自启未开启）'
} else {
    $q -split "`r?`n" |
        Where-Object { $_ -match '任务名|运行方式|要运行的任务|计划类型|登录模式|状态' } |
        ForEach-Object { '  ' + $_.Trim() }
}
Write-Host ''

# ---- 2) 与程序内 AutoStart.Set 完全相同的建任务命令 ----
# 注意：这里刻意复制 C# 里的参数，验证的就是代码实际执行的那条命令
Write-Host '=== 2) 尝试创建任务（与程序内相同的 schtasks 参数）===' -ForegroundColor Cyan
$tr = '"' + $Exe + '" --task-auto-start'
Write-Host "  /TR $tr"

$out = schtasks /Create /TN $taskPath /TR $tr /SC ONLOGON /RL HIGHEST /F 2>&1 | Out-String
$code = $LASTEXITCODE
Write-Host "  exit=$code"
Write-Host $out.Trim()
Write-Host ''

if ($code -ne 0) {
    Write-Host '=> 创建失败，上面的原始报错就是程序里 toast 应显示的内容' -ForegroundColor Red
    Write-Host '   若是“拒绝访问”，说明网络/组策略或 \Tasks 目录 ACL 限制，与本程序无关'
    Read-Host '回车退出'
    exit 1
}

# ---- 3) 校验任务配置 ----
Write-Host '=== 3) 任务配置校验 ===' -ForegroundColor Cyan
$taskXml = schtasks /Query /TN $taskPath /XML 2>&1 | Out-String
$checks = [ordered]@{
    '登录触发(LogonTrigger)'  = [bool]($taskXml -match '<LogonTrigger>')
    '没有开机触发(BootTrigger)' = -not ($taskXml -match '<BootTrigger>')
    '带 --task-auto-start'    = [bool]($taskXml -match '--task-auto-start')
    'exe 路径正确'            = [bool]($taskXml -match [regex]::Escape($Exe))
}
foreach ($k in $checks.Keys) {
    $v = $checks[$k]
    Write-Host ("  {0,-26} {1}" -f $k, $(if ($v) { 'OK' } else { 'FAIL' })) `
        -ForegroundColor $(if ($v) { 'Green' } else { 'Red' })
}
Write-Host ''
Write-Host '提示：ONLOGON 任务只在「用户登录」时触发，重启后需登录 Windows 才会拉起程序。'
Write-Host ''
Write-Host '测试任务已创建。是否需要立刻模拟一次登录触发？'
if ((Read-Host '输入 y 触发测试并等 30 秒，其它键跳过') -eq 'y') {
    schtasks /Run /TN $taskPath | Out-Null
    Start-Sleep -Seconds 3
    $p = Get-Process -Name 'easytier-game' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($p) {
        Write-Host "OK: 已拉起 easytier-game.exe (PID $($p.Id), Session $($p.SessionId))" -ForegroundColor Green
        Write-Host '（ONLOGON 方式下它有界面，正常显示主窗口或托盘）'
    } else {
        Write-Host 'FAIL: 没有进程被拉起，看 easytier\guiLogs\avalonia.log' -ForegroundColor Red
    }
}
