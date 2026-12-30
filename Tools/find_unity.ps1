# このプロジェクトと同じ版の Unity.exe を探して、その場所を返す。capture.ps1 と capture_editor.ps1 が使う
# 版は ProjectSettings/ProjectVersion.txt から読むので、Unity を更新してもここは直さなくてよい
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$versionLine = Select-String -Path "$root/ProjectSettings/ProjectVersion.txt" -Pattern "^m_EditorVersion: (\S+)"
$version = $versionLine.Matches[0].Groups[1].Value

# Unity Hub の標準の場所と、Hub の設定で変えたインストール先を順に見る
$folders = @("$env:ProgramFiles/Unity/Hub/Editor")
$hubSetting = "$env:APPDATA/UnityHub/secondaryInstallPath.json"
if (Test-Path $hubSetting) {
    $customFolder = Get-Content $hubSetting -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($customFolder) { $folders += $customFolder }
}

foreach ($folder in $folders) {
    $unity = "$folder/$version/Editor/Unity.exe"
    if (Test-Path $unity) { return $unity.Replace("\", "/") }
}
throw "Unity $version が見つからない。-Unity で Unity.exe の場所を指定する"
