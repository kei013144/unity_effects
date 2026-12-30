# README の映像を撮り直す。手順と設定値の説明は Docs/CAPTURE.md
#
# 使い方（リポジトリのフォルダで実行。エディターでこのプロジェクトを開いていないこと）:
#   ./Tools/capture.ps1                 全部を撮り直す
#   ./Tools/capture.ps1 -Name storm     1つだけ撮り直す
#   ./Tools/capture.ps1 -Name storm -SkipRecording     撮影済みの絵から変換だけをやり直す
param(
    [string[]]$Name = @("glass_kick", "endless_grass", "grass", "snow", "glass", "storm", "sand_wind", "sand_pile", "sand_steps", "sand_colors", "rebuild", "freeze"),
    [string]$Unity,
    [string]$Output = "Media",
    [switch]$SkipRecording
)

$ErrorActionPreference = "Stop"
$root = (Split-Path $PSScriptRoot -Parent).Replace("\", "/")
$frames = "$root/Recordings"
if (-not $Unity -and -not $SkipRecording) { $Unity = & "$PSScriptRoot/find_unity.ps1" }
if (-not [IO.Path]::IsPathRooted($Output)) { $Output = "$root/$Output" }
New-Item -ItemType Directory -Force $Output, $frames | Out-Null

# シーンを再生し、連番の絵を Recordings/<folder> に書き出す
# scene は名前だけなら CharacterStage のシーン。ほかのフォルダは Assets からのパスで指定する
function Save-Frames([string]$folder, [string]$scene, [string]$seconds, [string[]]$options = @()) {
    if ($SkipRecording) { return }
    if (Test-Path "$frames/$folder") { Remove-Item -Recurse -Force "$frames/$folder" }
    if (-not $scene.Contains("/")) { $scene = "Assets/CharacterStage/Scenes/$scene" }
    $arguments = @("-batchmode", "-projectPath", "`"$root`"", "-logFile", "`"$frames/$folder.log`"",
        "-executeMethod", "UnityEffects.Capture.Editor.CaptureCommand.Record",
        "-captureScene", "$scene.unity", "-captureSeconds", $seconds,
        "-captureFolder", "`"$frames/$folder`"") + $options
    $process = Start-Process $Unity $arguments -PassThru
    $null = $process.Handle
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "撮影に失敗: $frames/$folder.log" }
}

# 1秒60枚の絵から、README に貼る WebP、フル画質の MP4、再生前に見せる静止画を作る
# start と count は使う絵の番号と枚数、poster は静止画にする絵の番号
function Save-Video([string]$name, [int]$start, [int]$count, [int]$quality, [int]$poster, [string]$maxRate = "16M") {
    $source = @("-y", "-loglevel", "error", "-framerate", "60", "-start_number", $start, "-i", "$frames/$name/%04d.jpg", "-frames:v")
    $webpCount = [int][Math]::Floor($count * 30 / 60)
    ffmpeg @source $webpCount -vf "fps=30,scale=880:-2:flags=lanczos" -c:v libwebp_anim -quality $quality -compression_level 6 -loop 0 "$Output/$name.webp"
    if ($LASTEXITCODE -ne 0) { throw "WebP の作成に失敗: $name" }
    # コマごとの画質をそろえる。既定の設定では画質が数コマおきに変わり、待機のような小さい動きがかくついて見える
    ffmpeg @source $count -c:v libx264 -preset slow -crf 20 -bf 0 -x264-params "ipratio=1.1:aq-mode=3" -maxrate $maxRate -bufsize 32M -pix_fmt yuv420p -movflags +faststart "$Output/$name.mp4"
    if ($LASTEXITCODE -ne 0) { throw "MP4 の作成に失敗: $name" }
    ffmpeg -y -loglevel error -i ("$frames/$name/{0:D4}.jpg" -f $poster) -vf scale=1280:-2 -q:v 4 "$Output/${name}_poster.jpg"
    if ($LASTEXITCODE -ne 0) { throw "静止画の作成に失敗: $name" }
}

$wide = "-captureQuality", "video", "-captureSize", "1920,1080"
foreach ($item in $Name) {
    switch ($item) {
        "grass" {
            Save-Frames grass "Assets/Grassland/Scenes/Grassland" 22 "-captureQuality", "video", "-captureSize", "1920,816"
            Save-Video grass 12 1200 42 880 "14M"
        }
        "endless_grass" {
            Save-Frames endless_grass "Assets/ComputeBasics/Scenes/EndlessGrass" 20.5 $wide
            Save-Video endless_grass 10 1200 36 130 "14M"
        }
        "glass" {
            Save-Frames glass UnityChanGlass 30 "-captureQuality", "video", "-captureSize", "1920,816"
            Save-Video glass 24 1776 42 1000 "10M"
        }
        "snow" {
            Save-Frames snow "Assets/ComputeBasics/Scenes/SnowFloor" 14 $wide
            Save-Video snow 4 836 65 560
        }
        "glass_kick" {
            Save-Frames glass_kick UnityChanGlassKick 10.5 "-captureQuality", "video", "-captureSize", "1920,816"
            Save-Video glass_kick 8 616 50 310 "12M"
            # README の先頭に置くループ。WebP は、エディターで再生している画面の録画に差し替える
            if (-not $SkipRecording) { & "$PSScriptRoot/capture_editor.ps1" -Unity $Unity }
            python "$PSScriptRoot/make_kick_loop.py" "$frames/editor.mkv" "$Output/glass_kick"
            if ($LASTEXITCODE -ne 0) { throw "ループの作成に失敗: glass_kick" }
        }
        "storm" {
            Save-Frames storm UnityChanStorm 14 "-captureQuality", "video", "-captureSize", "1920,816"
            Save-Video storm 24 816 60 420
        }
        "sand_wind" {
            Save-Frames sand_wind UnityChanSandWind 11.5 ($wide + "-captureCamera", "0.65,1.05,-3.7,5,0,30")
            Save-Video sand_wind 80 592 65 300
        }
        "sand_pile" {
            Save-Frames sand_pile UnityChanSand 11 $wide
            Save-Video sand_pile 120 536 75 270
        }
        "rebuild" {
            Save-Frames rebuild UnityChanRebuild 8.6 $wide
            Save-Video rebuild 48 464 65 130
        }
        "freeze" {
            Save-Frames freeze UnityChanFreeze 7.5 $wide
            Save-Video freeze 56 392 75 222
        }
        "sand_steps" {
            foreach ($step in 0..2) { Save-Frames "sand_step$step" UnityChanSand 9 "-captureSandStep", "$step" }
            python "$PSScriptRoot/make_gif.py" "$frames/sand_step0" "$Output/sand_steps.gif" --folders "$frames/sand_step1" "$frames/sand_step2" --labels Fall Pile Avalanche --crop "300,40,780,540" --size 280x292 --start 44 --end 134
            if ($LASTEXITCODE -ne 0) { throw "GIF の作成に失敗: sand_steps" }
        }
        "sand_colors" {
            Save-Frames sand_colors UnityChanSand 11 "-captureCamera", "0,0.7,-1.5,22,0,30"
            Copy-Item "$frames/sand_colors/0164.png" "$Output/sand_colors.png"
        }
        default { throw "知らない名前: $item" }
    }
}
