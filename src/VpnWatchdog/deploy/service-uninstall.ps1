param(
  [string]$ServiceName = "VpnWatchdog"
)

# 需要管理员权限 / Requires admin

Write-Host "Uninstalling service: $ServiceName"

if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
  Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue
  sc.exe delete $ServiceName | Out-Host
} else {
  Write-Host "Service not found."
}
