param(
  [Parameter(Mandatory=$true)][string]$ExePath,
  [string]$ServiceName = "VpnWatchdog",
  [string]$DisplayName = "VpnWatchdog",
  [string]$Description = "VPN Watchdog service"
)

# 需要管理员权限 / Requires admin

Write-Host "Installing service: $ServiceName"

# 如果已存在，先停止并删除
if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
  Write-Host "Service exists, stopping..."
  Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue
  sc.exe delete $ServiceName | Out-Null
  Start-Sleep -Seconds 1
}

sc.exe create $ServiceName binPath= "`"$ExePath`"" start= auto DisplayName= "`"$DisplayName`"" | Out-Host
sc.exe description $ServiceName "`"$Description`"" | Out-Host

# 建议：延迟启动（可选）
sc.exe config $ServiceName start= delayed-auto | Out-Null

Write-Host "Starting service..."
Start-Service -Name $ServiceName

Write-Host "Done."
