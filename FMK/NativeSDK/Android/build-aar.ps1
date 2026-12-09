# 编译渠道 AAR 并复制到 Unity 工程
#
# 用法（本机已缓存 Gradle 时可显式指定）：
#   .\build-aar.ps1 `
#     -UnityClassesJar "C:\Program Files\Unity\Hub\Editor\2022.3.62f3c1\Editor\Data\PlaybackEngines\AndroidPlayer\Variations\mono\Release\Classes\classes.jar" `
#     -GradleBat "C:\Users\moto2\.cache\native-sdk-build\gradle-7.6.4\bin\gradle.bat" `
#     -JavaHome "C:\Program Files\Unity\Hub\Editor\2022.3.62f3c1\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK" `
#     -AndroidSdk "C:\Program Files\Unity\Hub\Editor\2022.3.62f3c1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK"
#
# 不传 GradleBat 时依次尝试：本目录 gradlew.bat → GRADLE_HOME → PATH 中的 gradle。

param(
    [string]$UnityClassesJar = "",
    [string]$GradleBat = "",
    [string]$JavaHome = "",
    [string]$AndroidSdk = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$libs = Join-Path $root "channel-sdk\libs"

if ($JavaHome -ne "") {
    if (-not (Test-Path (Join-Path $JavaHome "bin\java.exe"))) {
        throw "JavaHome 无效：$JavaHome"
    }
    $env:JAVA_HOME = $JavaHome
    $env:PATH = (Join-Path $JavaHome "bin") + ";" + $env:PATH
}

if ($AndroidSdk -ne "") {
    if (-not (Test-Path $AndroidSdk)) {
        throw "AndroidSdk 无效：$AndroidSdk"
    }
    $env:ANDROID_SDK_ROOT = $AndroidSdk
    $env:ANDROID_HOME = $AndroidSdk
}

if (-not (Test-Path $libs)) {
    New-Item -ItemType Directory -Path $libs | Out-Null
}

if ($UnityClassesJar -ne "") {
    Copy-Item -LiteralPath $UnityClassesJar -Destination (Join-Path $libs "unity-classes.jar") -Force
}

Push-Location $root
try {
    $gradleCmd = $null

    if ($GradleBat -ne "") {
        if (-not (Test-Path $GradleBat)) { throw "GradleBat 不存在：$GradleBat" }
        $gradleCmd = $GradleBat
    }
    elseif (Test-Path (Join-Path $root "gradlew.bat")) {
        $gradleCmd = Join-Path $root "gradlew.bat"
    }
    elseif ($env:GRADLE_HOME -and (Test-Path (Join-Path $env:GRADLE_HOME "bin\gradle.bat"))) {
        $gradleCmd = Join-Path $env:GRADLE_HOME "bin\gradle.bat"
    }
    elseif (Get-Command gradle -ErrorAction SilentlyContinue) {
        $gradleCmd = "gradle"
    }
    else {
        throw "未找到 gradle：请安装 Gradle 7.6.x，或用 -GradleBat 指定 gradle.bat"
    }

    & $gradleCmd ":channel-sdk:assembleRelease" --no-daemon --console=plain
    if ($LASTEXITCODE -ne 0) {
        throw "Gradle 构建失败，exit=$LASTEXITCODE"
    }

    $aar = Join-Path $root "channel-sdk\build\outputs\aar\channel-sdk-release.aar"
    if (-not (Test-Path $aar)) {
        throw "未生成 AAR：$aar"
    }

    $dest = [System.IO.Path]::GetFullPath((Join-Path $root "..\..\Assets\Plugins\Android"))
    if (-not (Test-Path $dest)) {
        New-Item -ItemType Directory -Path $dest | Out-Null
    }

    Copy-Item -LiteralPath $aar -Destination $dest -Force
    Write-Output "AAR 已复制到：$dest"
}
finally {
    Pop-Location
}
