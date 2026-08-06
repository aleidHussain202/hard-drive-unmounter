Write-Host '=== Disks ==='
Get-Disk | ForEach-Object { "Disk#{0}  {1}  bus={2}  path={3}" -f $_.Number, $_.FriendlyName, $_.BusType, $_.Path }

Write-Host ''
Write-Host '=== DiskDrive class nodes (InstanceId) ==='
Get-PnpDevice -Class DiskDrive -PresentOnly | ForEach-Object { $_.InstanceId }

Write-Host ''
Write-Host '=== Partitions / friendly per volume ==='
Get-Volume | Where-Object { $_.DriveLetter } | ForEach-Object { "{0}  {1}  ({2})  DeviceId={3}" -f $_.DriveLetter, $_.FileSystemLabel, $_.FileSystem, $_.Path }