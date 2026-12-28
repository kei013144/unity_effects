# Unity エディターの画面ごと、再生中の様子を録画する。手順の説明は Docs/CAPTURE.md
#
# 使い方（リポジトリのフォルダで実行。このプロジェクトのエディターは閉じておくこと）:
#   ./Tools/capture_editor.ps1
# 録画が終わるまで約 1 分、Unity の画面が最前面に出る。画面がそのまま写るので、ほかの窓を重ねないこと
param(
    [string]$Scene = "Assets/CharacterStage/Scenes/UnityChanGlassKick.unity",
    [string]$Size = "3840,1529",
    [int]$Seconds = 40,
    [string]$Output = "Recordings/editor.mkv",
    [string]$Unity = "C:/Program Files/Unity/Hub/Editor/6000.7.1f1/Editor/Unity.exe"
)

$ErrorActionPreference = "Stop"
$root = (Split-Path $PSScriptRoot -Parent).Replace("\", "/")
if (-not [IO.Path]::IsPathRooted($Output)) { $Output = "$root/$Output" }
$log = "$root/Recordings/editor.log"
$layout = "$root/UserSettings/Layouts/default-6000.dwlt"

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class CaptureWindow
{
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
}
"@

# 窓の並びを標準に変えて録画するので、終わったら元の並びに戻す
if (Test-Path $layout) { Copy-Item $layout "$layout.bak" -Force }
if (Test-Path $log) { Remove-Item $log }
$arguments = @("-projectPath", "`"$root`"", "-logFile", "`"$log`"", "-executeMethod", "UnityEffects.Capture.Editor.CaptureCommand.PlayInEditor",
    "-captureScene", $Scene, "-captureSize", $Size)
$process = Start-Process $Unity $arguments -PassThru
$null = $process.Handle
try {
    $deadline = (Get-Date).AddMinutes(5)
    while (-not ((Test-Path $log) -and (Select-String -Path $log -Pattern "Opening scene|Loaded scene" -Quiet))) {
        if ($process.HasExited -or (Get-Date) -gt $deadline) { throw "エディターの起動に失敗: $log" }
        Start-Sleep -Milliseconds 500
    }
    Start-Sleep 2
    $process.Refresh()
    [void][CaptureWindow]::ShowWindow($process.MainWindowHandle, 3)
    [void][CaptureWindow]::SetForegroundWindow($process.MainWindowHandle)
    ffmpeg -y -loglevel error -f lavfi -i "ddagrab=framerate=60:draw_mouse=0" -t $Seconds -c:v hevc_nvenc -preset p5 -qp 10 "$Output"
    if ($LASTEXITCODE -ne 0) { throw "録画に失敗" }
    if (-not (Select-String -Path $log -Pattern "\[Capture\] game view low False" -Quiet)) { throw "Game ビューの設定に失敗: $log" }
}
finally {
    if (-not $process.HasExited) {
        [void]$process.CloseMainWindow()
        if (-not $process.WaitForExit(30000)) { $process.Kill(); $process.WaitForExit() }
    }
    if (Test-Path "$layout.bak") { Move-Item "$layout.bak" $layout -Force }
}
