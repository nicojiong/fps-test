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
