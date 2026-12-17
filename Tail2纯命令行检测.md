# Tail2 录像帧率检测 · 纯命令行

只需 Windows PowerShell 和 FFmpeg 附带的 FFprobe。无需安装或打开 Tail2 图形工具。以下路径均为示例，请换成实际视频路径。

## 1. 确认环境

打开 PowerShell，运行下列命令。能看到版本号即可继续。如果找不到命令，请安装 FFmpeg 并将包含 ffprobe 的 bin 目录加入 PATH，然后重新打开 PowerShell。

```powershell
ffprobe -version
```

## 2. 不用脚本文件，直接查看视频信息

```powershell
$video = 'E:\DCIM\100MEDIA\VIDN0002.MP4'
ffprobe -v error -select_streams v:0 -show_entries stream=avg_frame_rate,time_base,nb_frames,duration -of default=nw=1 "$video"
```

| 参数 | 含义 | 原片示例 |
|---|---|---|
| `-v error` | 只显示错误日志 | 正常时不显示版本信息 |
| `-select_streams v:0` | 选择第一路视频，跳过音频 | 第一条视频流 |
| `avg_frame_rate` | 文件平均帧率，分子除以分母 | 1523500/50783 ≈ 30.000197 fps |
| `time_base` | 时间戳一个刻度代表的秒数 | 1/1000，即 1 毫秒 |
| `nb_frames` | 视频流记录的帧数 | 3047 |
| `duration` | 视频流总时长，单位为秒 | 101.566 |

## 3. 直接粘贴命令快筛

修改前三行即可调整文件、目标帧率和容差。快筛只看平均值，不能确认帧间隔是否正常。

```powershell
$video = 'E:\DCIM\100MEDIA\VIDN0002.MP4'
$target = [decimal]30
$tol = [decimal]'0.005'
$rate = & ffprobe -v error -select_streams v:0 -show_entries stream=avg_frame_rate -of csv=p=0 "$video"
if ($LASTEXITCODE -ne 0 -or "$rate" -notmatch '^([1-9][0-9]*)/([1-9][0-9]*)$') { throw '无法读取有效平均帧率，请复核原片' }
$n = [decimal]$Matches[1]
$d = [decimal]$Matches[2]
$delta = [Math]::Abs($n - $target * $d)
$result = if ($delta -le $tol * $d) { '快筛通过' } else { '快筛超差' }
'平均 FPS {0:F6}    绝对误差 {1:F6} fps    {2}' -f ($n/$d), ($delta/$d), $result
```

以实测原片为例，输出为 `平均 FPS 30.000197    绝对误差 0.000197 fps    快筛通过`。

## 4. 直接导出逐帧时间戳

沿用上一节的 $video。下面的命令逐帧解码，保存每帧的显示时间戳和持续时间，并查看首尾记录。当前目录的同名文本会被覆盖。

```powershell
ffprobe -v error -select_streams v:0 -show_entries frame=pts,duration -of compact=p=0 "$video" | Set-Content -Encoding utf8 .\frames.txt
Get-Content .\frames.txt -TotalCount 3
Get-Content .\frames.txt -Tail 3
```

按 PTS 记录计数，忽略空行或附加信息。首末帧之间有 N−1 个间隔。原片首帧 PTS 为 0，末帧 PTS 为 101533，时间基为 1/1000。

```text
时间戳帧率 = (帧数 − 1) ÷ [(末帧 PTS − 首帧 PTS) × 时间基]
           = 3046 ÷ [(101533 − 0) × 0.001]
           ≈ 30.000098 fps
绝对误差   ≈ 0.000098 fps，满足 ±0.005 fps
```

末帧自身的持续时间不计入首末帧跨度，因此这里用 101.533 秒。原片 3046 个间隔均为 33 或 34 毫秒，符合毫秒时间基下的 30 fps 节奏。

## 5. 自动逐帧判定、批量检测及 CSV 导出

在 [Test-Fps.ps1](Test-Fps.ps1) 所在目录打开 PowerShell。脚本只调用 PATH 中的 ffprobe。默认逐帧检测，目标 30 fps，容差 0.005 fps。可单独复制下列任一命令。

```powershell
# 单文件逐帧检测，列出所有字段
.\Test-Fps.ps1 'E:\DCIM\100MEDIA\VIDN0002.MP4' | Format-List

# 自定义目标和容差（仅适用于设为 60 fps 的素材）
.\Test-Fps.ps1 'D:\录像\60fps.mp4' -Target 60 -Tolerance 0.005

# 递归快筛整个目录
.\Test-Fps.ps1 'E:\DCIM\100MEDIA' -Quick | Format-Table 文件,判定,平均FPS,绝对误差

# 逐帧检测整个目录，先显示结果，再保存为 Excel 可打开的 CSV
$rows = .\Test-Fps.ps1 'E:\DCIM\100MEDIA' -Target 30 -Tolerance 0.005
$rows | Format-Table 文件,判定,时间戳FPS,绝对误差,说明 -AutoSize
$rows | Export-Csv .\fps-report.csv -NoTypeInformation -Encoding UTF8 -NoClobber
```

固定目标模式适用于相同档位的录像。CSV 已存在时请换文件名。逐帧模式下，长、短间隔分别指超过目标周期 1.5 倍、低于 0.5 倍的正间隔。重复和倒退另计。

| 结果 | 如何理解 |
|---|---|
| PASS | PTS 和平均帧率均在范围内，未发现上述异常。恰好达到容差仍合格 |
| FAIL | 帧数和时间戳可用于判定，PTS 帧率超差 |
| 待复核 | 帧数不符、PTS 重复或倒退，或 PTS 帧率合格但平均值未知、超差或间隔异常 |
| 错误 | 文件无法读取、解码失败或有效数据不足 |
| 快筛通过 / 快筛超差 | 只对文件平均值做判断，未检查逐帧数据 |

检测反映录像文件的时间轴。验证真实多机同步还需拍摄共同计时器。

### 5.1 同一目录混有 9 种帧率的录像

在 PowerShell 运行以下命令，脚本会递归扫描子目录，逐文件选择目标并逐帧判定。只需替换录像目录。

```powershell
$rows = .\Test-Fps.ps1 'E:\DCIM\100MEDIA' -AutoTarget -Tolerance 0.005
$rows | Format-Table 文件,目标,时间戳FPS,绝对误差,判定,说明 -AutoSize
$rows | Export-Csv .\fps-mixed.csv -NoTypeInformation -Encoding UTF8 -NoClobber
```

仅支持 23.98、25、29.97、30、48、50、59.94、60、120 fps。23.98、29.97、59.94 分别按 24000/1001、30000/1001、60000/1001 计算，其他档按标注值计算。报告显示实际计算目标。默认验收容差为 ±0.005 fps。

自动模式按文件平均帧率选择最近档位，120 档的最大分档距离为 0.25 fps（119.75 至 120.25），其余档位为 0.05 fps。距离相同、超出范围、平均值未知或更接近 24 而非 23.98 的文件均待复核，跳过逐帧检测。24 fps 不自动分档。以文件平均值 119.8855 fps 为例，目标档位为 120 fps，按 119.995 至 120.005 fps 验收。自动推断无法验证相机原始设置，若设备录错档位，结果可能误判。已知录制设置时建议手动指定目标。

手动复测时使用 `-Target 29.97` 等档位名称，不与 `-AutoTarget` 同时使用。默认不传参数仍按 30 fps 检测。第 3 节的独立快筛示例直接使用数值，分数档请选择脚本的 `-Quick -AutoTarget`。

## 6. Test-Fps.ps1 如何自动逐帧判定

### 逐帧检测流程

```text
输入视频文件
      ↓
读取视频基础信息
      ↓
逐帧读取 PTS 时间戳
      ↓
统计总帧数、首帧和末帧时间戳
      ↓
检查每一帧的时间间隔
      ↓
计算实际平均帧率
      ↓
计算与目标帧率的绝对误差
      ↓
判断是否符合 ±0.005 fps 标准
      ↓
输出 PASS / FAIL / 待复核
```

上图使用默认容差。启用 `-AutoTarget` 时，脚本在读取基础信息后选择目标档位，无法确定档位时直接输出「待复核」。读取或解码失败时输出「错误」。

脚本默认检查两件事：**整段录像平均每秒显示多少帧，以及相邻画面之间有没有异常的时间间隔。** 只有加上 `-Quick` 才会跳过逐帧检查。整个过程只读取原片。

### 6.1 从视频中读取哪些数据

脚本先调用 FFprobe 读取第一路视频流的时间基、文件平均帧率和声明帧数，再按解码输出顺序读取每一帧的显示时间戳（PTS）。下面两条命令可以分别查看脚本使用的原始数据。

```powershell
$video = 'E:\DCIM\100MEDIA\VIDN0002.MP4'
ffprobe -v error -select_streams v:0 -show_entries stream=time_base,avg_frame_rate,nb_frames -of json "$video"
ffprobe -v error -select_streams v:0 -show_entries frame=pts -of compact=p=0 "$video"
```

脚本每读到一帧，就将帧数加一，并用当前 PTS 减去上一帧 PTS，检查间隔。它还会记住首帧和末帧的 PTS，供最后计算全片帧率。文件提供了有效的 `nb_frames` 时，脚本会把它与逐帧统计的帧数核对。

### 6.2 为什么平均帧率相同，结果可能不同

假设两段视频各有 7 帧，从第 1 帧出现到第 7 帧出现，经过了 6 个间隔。

| 视频 | 连续 6 个帧间隔（毫秒） | 总跨度 | 时间戳帧率 |
|---|---|---:|---:|
| A | 33、34、33、33、34、33 | 200 毫秒 | 30 fps |
| B | 33、34、16、50、34、33 | 200 毫秒 | 30 fps |

两段视频都是 6 ÷ 0.2 = 30 fps，但 B 有一次间隔只有 16 毫秒。如果其他检查均正常，A 会通过，B 会标为「待复核」。

脚本用 `1000 ÷ 目标帧率` 算出理论帧间隔。以 30 fps 为例，理论间隔约为 33.333 毫秒。

| 相邻两帧的时间差 | 脚本如何记录 | 30 fps 示例 |
|---|---|---|
| 小于 0 | 时间戳倒退 | −33 毫秒 |
| 等于 0 | 时间戳重复 | 0 毫秒 |
| 大于 0 且小于理论间隔的 0.5 倍 | 短间隔 | 16 毫秒 |
| 理论间隔的 0.5 至 1.5 倍，含两端 | 不计为长短间隔异常 | 33、34、50 毫秒 |
| 大于理论间隔的 1.5 倍 | 长间隔，可能缺帧 | 67、100 毫秒 |

这些阈值用于定位异常。长间隔本身不能证明相机丢了画面。**±0.005 fps 用于全片帧率验收，不逐帧套用。**

### 6.3 从实测数据算出 PASS

以第 4 节的 `VIDN0002.MP4` 为例，3047 帧之间有 3046 个间隔。首末帧相差 101533 个刻度，每个刻度为 1/1000 秒。

```text
时间戳帧率 = (3047 − 1) ÷ (101533 × 0.001) ≈ 30.00009849 fps
绝对误差   = |30.00009849 − 30|            ≈ 0.00009849 fps
允许范围   = 29.995 至 30.005 fps，含两个端点
```

这段原片的时间戳帧率和文件平均帧率（约 30.000197 fps）都在范围内，帧数一致，3046 个间隔均为 33 或 34 毫秒，因此判定为 **PASS**。

为避免显示值四舍五入影响边界判定，脚本会先比较原始数值。设时间基为 a/b，令 X = (帧数 − 1) × b，Y = (末帧 PTS − 首帧 PTS) × a。仅当 `|X − 目标帧率 × Y| > 容差 × Y` 时，时间戳帧率才算超差。

### 6.4 多项检查同时异常时，哪个结果优先

逐帧模式按以下顺序判定，命中第一项后即确定结果。

1. **错误**：读取或解码失败、时间基或 PTS 无效，或有效帧少于两帧。
2. **待复核**：PTS 重复或倒退，或文件声明的有效帧数与逐帧计数不符。
3. **FAIL**：时间戳帧率的绝对误差大于容差。
4. **待复核**：时间戳帧率合格，但文件平均帧率未知、超差，或存在长短间隔异常。
5. **PASS**：其余检查均通过。

## 7. 不保存脚本也能运行完整检测

将下面整段粘贴到 PowerShell 即可执行。最后一行指定待测视频，也可换成目录。代码与独立脚本相同。

```powershell
& {
param(
    [Parameter(Mandatory=$true,Position=0)][string]$Path,
    [decimal]$Target=30, [decimal]$Tolerance='0.005',
    [switch]$Quick, [switch]$AutoTarget
)
$ErrorActionPreference='Stop'
if ($AutoTarget -and $PSBoundParameters.ContainsKey('Target')) {throw '请在 -AutoTarget 和 -Target 中二选一'}
if ($Target -le 0 -or $Tolerance -lt 0) {throw '目标必须大于零，容差不能为负'}
# 全部目标按 1001 倍保存，避免分数档比较时提前舍入
$rates=@(24000,25025,30000,30030,48048,50050,60000,60060,120120)
if(!$AutoTarget -and $Target -notin @([decimal]'23.98',25,[decimal]'29.97',30,48,50,[decimal]'59.94',60,120)){
    throw '目标档位仅支持 23.98、25、29.97、30、48、50、59.94、60、120 fps'
}
$manual=$Target*1001
if($Target -eq [decimal]'23.98'){$manual=24000}
if($Target -eq [decimal]'29.97'){$manual=30000}
if($Target -eq [decimal]'59.94'){$manual=60000}
$probe=(Get-Command ffprobe -CommandType Application -ErrorAction Stop).Source
$item=Get-Item -LiteralPath $Path
$files=if($item.PSIsContainer){
    Get-ChildItem -LiteralPath $item.FullName -File -Recurse | Where-Object Extension -In '.mp4','.mov','.mkv','.m4v','.ts','.avi','.mts','.m2ts','.webm','.flv','.mxf'
}else{$item}
if(!$files){throw '目录内没有视频'}
foreach($file in $files){
    $p=$file.FullName
    $r=[ordered]@{文件=$file.Name;判定='';平均FPS=$null;时间戳FPS=$null;绝对误差=$null;目标=$Target;容差=$Tolerance;帧数=$null;长间隔=0;短间隔=0;重复=0;倒退=0;说明='';路径=$p}
    if($AutoTarget){$r.目标=$null}
    try{
        $json=& $probe -v error -select_streams v:0 -show_entries stream=time_base,avg_frame_rate,nb_frames -of json $p
        if($LASTEXITCODE){throw '读取视频流失败'}
        $s=($json -join "`n" | ConvertFrom-Json).streams | Select-Object -First 1
        if(!$s){throw '无视频流'}
        $known=$s.avg_frame_rate -match '^([1-9]\d*)/([1-9]\d*)$'
        $bad=$false
        if($known){
            $u=[decimal]$Matches[1]; $v=[decimal]$Matches[2]
            $r.平均FPS=$u/$v
        }
        $goal=$manual
        if($AutoTarget){
            $goal=0
            if($known){
                $best=[decimal]'0.05'*$v*1001
                foreach($rate in $rates){
                    $gap=[math]::Abs($u*1001-$v*$rate)
                    if($gap -lt $best -or ($gap -eq $best -and $goal -eq 0)){
                        $best=$gap; $goal=$rate
                    }elseif($gap -eq $best){$goal=-1}
                }
                if([math]::Abs($u-120*$v) -le [decimal]"0.25"*$v){$goal=120120}
                if($goal -eq 24000 -and [math]::Abs($u-24*$v)*1001 -le $best){$goal=0}
            }
            if($goal -le 0){
                $r.判定='待复核'; $r.说明='无法确定档位，请手动指定目标'
                $r.长间隔=$r.短间隔=$r.重复=$r.倒退=$null
                [pscustomobject]$r
                continue
            }
        }
        $Target=[decimal]$goal/1001
        $r.目标=[math]::Round($Target,10)
        if($known){$bad=[math]::Abs($u*1001-$v*$goal) -gt $Tolerance*$v*1001}
        if($Quick){
            $r.说明='仅快筛，未检查帧间隔'
            $r.长间隔=$r.短间隔=$r.重复=$r.倒退=$null
            $r.判定=if(!$known){'待复核'}elseif($bad){'快筛超差'}else{'快筛通过'}
            if($known){$r.绝对误差=[math]::Abs($u/$v-$Target)}
        }else{
            if($s.time_base -notmatch '^([1-9]\d*)/([1-9]\d*)$'){throw '时间基无效'}
            $a=[decimal]$Matches[1]; $b=[decimal]$Matches[2]
            $n=0; $invalid=$false
            & $probe -v error -select_streams v:0 -show_entries frame=pts -of compact=p=0 $p 2>&1 | ForEach-Object {
                if($_ -is [System.Management.Automation.ErrorRecord]){$invalid=$true}
                elseif($_ -match '^pts=(-?\d+)(\||$)'){
                    $pts=[decimal]$Matches[1]
                    if(!$n){$first=$pts}else{
                        $d=($pts-$last)*$a*$Target
                        if($d -lt 0){$r.倒退++}
                        elseif($d -eq 0){$r.重复++}
                        elseif(2*$d -gt 3*$b){$r.长间隔++}
                        elseif(2*$d -lt $b){$r.短间隔++}
                    }
                    $last=$pts; $n++
                }elseif($_ -like 'pts=*'){$invalid=$true}
            }
            $r.帧数=$n
            if($LASTEXITCODE -or $invalid -or $n -lt 2){throw '解码失败、PTS 无效或帧数不足'}
            if($r.重复 -or $r.倒退){$r.判定='待复核';$r.说明='PTS 重复或倒退'}
            else{
                $x=($n-1)*$b; $y=($last-$first)*$a
                $r.时间戳FPS=$x/$y; $r.绝对误差=[math]::Abs($x/$y-$Target)
                $fail=[math]::Abs($x*1001-$y*$goal) -gt $Tolerance*$y*1001
                $mismatch=$s.nb_frames -match '^[1-9]\d*$' -and [long]$s.nb_frames -ne $n
                $notes=@()
                if($fail){$notes+='PTS 帧率超差'}
                if(!$known){$notes+='平均帧率未知'}elseif($bad){$notes+='平均帧率超差'}
                if($r.长间隔 -or $r.短间隔){$notes+='帧间隔异常'}
                if($mismatch){$notes+='帧数不符'}
                $r.说明=$notes -join '，'
                $r.判定=if($mismatch){'待复核'}elseif($fail){'FAIL'}elseif($notes.Count){'待复核'}else{'PASS'}
            }
        }
    }catch{$r.判定='错误';$r.说明=$_.Exception.Message}
    [pscustomobject]$r
}
} -Path 'E:\DCIM\100MEDIA\VIDN0002.MP4' -Target 30 -Tolerance 0.005
```
