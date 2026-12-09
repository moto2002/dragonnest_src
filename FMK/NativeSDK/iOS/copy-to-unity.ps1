# 把 iOS 插件源码复制到 Unity 工程（Assets/Plugins/iOS）
#
# 用法：.\copy-to-unity.ps1
# 真实渠道接入时，用渠道提供的 .a/.framework/.mm 替换这里的占位文件。

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dest = [System.IO.Path]::GetFullPath((Join-Path $root "..\..\Assets\Plugins\iOS"))

if (-not (Test-Path $dest)) {
    New-Item -ItemType Directory -Path $dest | Out-Null
}

Copy-Item -LiteralPath (Join-Path $root "ChannelSDK.h") -Destination $dest -Force
Copy-Item -LiteralPath (Join-Path $root "ChannelSDK.mm") -Destination $dest -Force

Write-Output "iOS 插件已复制到：$dest"
