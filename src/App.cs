using System;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;
using System.Security;
using System.Text;

class Result {
 public static string[] headers="文件|判定|平均 FPS|PTS FPS|绝对误差|目标 FPS|容差 ±|模式|说明|帧数|最短 ms|平均 ms|最长 ms|标准差 ms|长间隔|短间隔|重复 PTS|倒退|疑似缺帧数|首帧时长 ms|尾帧时长 ms|时间基|平均帧率原值|完整路径|异常示例|检测日志".Split('|');
 public string[] cells=Enumerable.Repeat("",headers.Length).ToArray();
 public List<double> trend=new List<double>();
 public SortedDictionary<double,int> hist=new SortedDictionary<double,int>();
 readonly List<long> timestamps=new List<long>();
 decimal frameGoal,unitNum,unitDen;
 public bool HasFrames {get{return timestamps.Count>=2 && cells[10]!="";}}
 string IntervalState(decimal ticks){
  if(ticks<0)return "时间戳倒退";
  if(ticks==0)return "时间戳重复";
  decimal twice=2*ticks*unitNum*frameGoal,period=1001*unitDen;
  return twice>3*period?"长间隔（疑似缺帧）":twice<period?"短间隔":"正常";
 }
 public void WriteFrames(string path){
  if(!HasFrames)throw new InvalidOperationException("请先完成逐帧检测。");
  var ci=System.Globalization.CultureInfo.InvariantCulture;
  decimal ideal=1001000m/frameGoal;
  string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   using(var w=new StreamWriter(tmp,false,new UTF8Encoding(true),65536)){
    w.WriteLine("帧序号,原始PTS,时间基,PTS(ms),相对首帧时间(s),实际间隔(ms),理论间隔(ms),间隔偏差(ms),状态,目标FPS");
    for(int i=0;i<timestamps.Count;i++){
     decimal pts=timestamps[i],ticks=i==0?0:pts-timestamps[i-1],ms=ticks*unitNum*1000/unitDen;
     w.WriteLine(string.Format(ci,"{0},{1},{2},{3:F6},{4:F9},{5},{6:F6},{7},{8},{9:0.##########}",
      i+1,pts,cells[21]+" s",pts*unitNum*1000/unitDen,(pts-timestamps[0])*unitNum/unitDen,
      i==0?"":ms.ToString("F6",ci),ideal,i==0?"":(ms-ideal).ToString("F6",ci),
      i==0?"起始帧":IntervalState(ticks),frameGoal/1001));
    }
   }
   if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 public static readonly string[] Tips={
  "视频文件名。双击这一行查看详情","全片 PTS 误差 ≤ 容差且其他检查正常时通过，具体原因见说明",
  "文件平均 FPS = avg_frame_rate 的分子 ÷ 分母",
  "时间戳 FPS = (帧数 − 1) ÷ [(末帧 PTS − 首帧 PTS) × 时间基]，时间基单位为秒",
  "绝对误差 = |时间戳 FPS − 目标 FPS|。快筛改用 |文件平均 FPS − 目标 FPS|",
  "目标 FPS = 所选档位的计算值。23.98、29.97、59.94 分别按 24000、30000、60000 除以 1001 计算",
  "合格范围 = [目标 FPS − 容差，目标 FPS + 容差]，包含端点",
  "逐帧读取 PTS 并检查每对相邻帧，快筛仅读取文件平均帧率","异常或待复核原因",
  "逐帧模式统计读到的帧数 N，共 N − 1 个相邻间隔。快筛显示文件声明帧数",
  "最短间隔 = min(相邻 PTS 差 × 时间基 × 1000)",
  "平均间隔 = (末帧 PTS − 首帧 PTS) × 时间基 × 1000 ÷ (帧数 − 1)",
  "最长间隔 = max(相邻 PTS 差 × 时间基 × 1000)",
  "总体标准差 = √[Σ(实际间隔 − 平均间隔)² ÷ 间隔数]",
  "长间隔次数：实际间隔 > 1.5 × (1000 ÷ 目标 FPS) 毫秒",
  "短间隔次数：0 < 实际间隔 < 0.5 × (1000 ÷ 目标 FPS) 毫秒",
  "当前 PTS = 上一帧 PTS 的次数","当前 PTS < 上一帧 PTS 的次数",
  "疑似缺帧数 = 对所有长间隔累加 [四舍六入五取偶(实际间隔 ÷ 理论间隔) − 1]",
  "首帧时长 = 首帧 duration × 时间基 × 1000","尾帧时长 = 尾帧 duration × 时间基 × 1000",
  "时间基 = 每个 PTS 刻度对应的秒数。PTS 毫秒 = PTS × 时间基 × 1000",
  "FFprobe 返回的 avg_frame_rate 原始分数","原始视频所在位置","前 20 个异常间隔，完整数据可导出逐帧 CSV"};
 public string Tip(int col){
  string tip=Tips[col];
  if(col==0)return tip+"\n"+cells[23];
  if(col==2&&cells[2]!="")return tip+"\n"+cells[22]+" ≈ "+cells[2];
  if(col==3&&cells[3]!="")return tip+"\n("+cells[9]+" − 1) ÷ [("+lastPts+" − "+firstPts+") × "+cells[21]+"] ≈ "+cells[3];
  if(col==4&&cells[4]!="")return tip+"\n|"+(cells[3]==""?cells[2]:cells[3])+" − "+cells[5]+"| ≈ "+cells[4];
  if(col==6&&cells[5]!="")return tip+"\n"+cells[5]+" ± "+cells[6]+" fps";
  if(col==8&&cells[8]!="")return cells[8];
  return tip;
 }
 public Result(string file){cells[0]=Path.GetFileName(file);cells[1]="等待";cells[23]=file;}
 static string F(decimal x){return x.ToString("0.000000####");}
 void Probe(string args,Action<string> handle,CancellationToken ct){
  var info=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffprobe.exe"),
   "-v error -select_streams v:0 "+args+" \""+cells[23]+"\""){
   UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardErrorEncoding=Encoding.UTF8};
  using(var p=Process.Start(info))
  using(ct.Register(()=>{try{p.Kill();}catch{}})){
   string error=null;
   p.ErrorDataReceived+=(s,e)=>{if(error==null && !string.IsNullOrWhiteSpace(e.Data))error=e.Data;};
   p.BeginErrorReadLine();
   try{
    string line;
    while((line=p.StandardOutput.ReadLine())!=null){ct.ThrowIfCancellationRequested();if(line.Length>0)handle(line);}
    p.WaitForExit();ct.ThrowIfCancellationRequested();
    if(p.ExitCode!=0 || error!=null)throw new Exception(error??"读取失败");
   }finally{if(!p.HasExited)p.Kill();}
  }
 }
 public static readonly decimal[] Modes={23.98m,25,29.97m,30,48,50,59.94m,60,120};
 static decimal Scaled(decimal mode){
  return mode==23.98m?24000:mode==29.97m?30000:mode==59.94m?60000:mode*1001;
 }
 static decimal Identify(decimal u,decimal v){
  if(Math.Abs(u-120*v)<=0.25m*v)return 120;
  decimal best=0.05m*v*1001,choice=0;
  foreach(decimal mode in Modes){
   decimal gap=Math.Abs(u*1001-v*Scaled(mode));
   if(gap<best || (gap==best && choice==0)){best=gap;choice=mode;}
   else if(gap==best)choice=-1;
  }
  if(choice==23.98m && Math.Abs(u-24*v)*1001<=best)return 0;
  return choice;
 }
 public List<string> segments=new List<string>();
 public string Log(){
  var c=cells;
  var log=new StringBuilder();
  log.AppendLine(c[0]+"    "+c[1]+"    "+c[7]+"    "+c[8]);
  log.AppendLine("源文件  "+c[23]);
  log.AppendLine("流信息  平均 FPS "+c[2]+"  ("+c[22]+")    时间基 "+c[21]+"    帧数 "+c[9]);
  decimal t,a;
  if(decimal.TryParse(c[5],out t)&&decimal.TryParse(c[6],out a)){
   log.AppendLine("目标 "+t+" fps    合格范围 "+(t-a)+" 至 "+(t+a)+" fps    理论间隔 "+(1000/t).ToString("F6")+" ms");
   if(c[7].StartsWith("自动"))log.AppendLine("按平均帧率推定档位，若与相机设置不同，请指定目标后点击「重测选中」。");
   if(t==120)log.AppendLine("120 档按 120.000000 fps 验收。平均 FPS 和 PTS FPS 均为实测值。");
  }
  if(c[10]!=""){
   log.AppendLine("首末 PTS  "+firstPts+" → "+lastPts+"    解码前声明帧数 "+declared);
   log.AppendLine("PTS FPS "+c[3]+"    绝对误差 "+c[4]+" fps");
   log.AppendLine("帧间隔 ms    最短 "+c[10]+"    平均 "+c[11]+"    最长 "+c[12]);
   log.AppendLine("长间隔 "+c[14]+"    短间隔 "+c[15]+"    重复 "+c[16]+"    倒退 "+c[17]+"    疑似缺帧 "+c[18]);
   log.AppendLine("异常间隔（前 20 处）    "+(c[24]==""?"无":c[24].Replace(" / ",Environment.NewLine)));
   log.AppendLine("分段数据（仅供定位，最终验收按全片）");
   foreach(string line in segments)log.AppendLine(line);
  }else log.AppendLine("没有完整逐帧统计。请检查上方说明，选择目标并勾选逐帧检测后重测。");
  return log.ToString();
 }
 long firstPts,lastPts;
 string declared;
 public void Run(decimal target,decimal tol,bool deep,CancellationToken ct,Action<int> progress){
  var c=cells;c[5]=target==0?"":target.ToString();c[6]=tol.ToString();c[7]=(target==0?"自动·":"")+(deep?"逐帧":"快筛");
  try{
   var meta=new Dictionary<string,string>();
   Probe("-show_entries stream=time_base,avg_frame_rate,nb_frames -of default=nw=1",l=>{
    var a=l.Split('=');if(a.Length==2)meta[a[0]]=a[1];},ct);
   if(!meta.ContainsKey("time_base"))throw new Exception("未找到视频流");
   c[21]=meta["time_base"];c[22]=meta["avg_frame_rate"];
   var r=c[22].Split('/');decimal u=decimal.Parse(r[0]),v=decimal.Parse(r[1]);
   bool known=u>0&&v>0;
   if(known)c[2]=F(u/v);
   if(meta.ContainsKey("nb_frames"))c[9]=meta["nb_frames"];
   declared=c[9];
   if(target==0){
    target=known?Identify(u,v):0;
    if(target<=0){c[1]="待复核";c[8]="无法确定档位，请手动指定目标";return;}
   }
   decimal goal=Scaled(target);
   target=goal/1001;
   c[5]=target.ToString("0.##########");
   bool bad=known&&Math.Abs(u*1001-v*goal)>tol*v*1001;
   if(!deep){
    if(known)c[4]=F(Math.Abs(u/v-target));
    c[1]=!known?"待复核":bad?"快筛超差":"快筛通过";c[8]="仅检查平均帧率";return;
   }
   var b=c[21].Split('/');decimal num=decimal.Parse(b[0]),den=decimal.Parse(b[1]),tick=num/den;
   frameGoal=goal;unitNum=num;unitDen=den;
   long first=0,last=0,start=0;int n=0,large=0,small=0,dup=0,back=0,block=0;
   double min=double.MaxValue,max=0,mean=0,m2=0,missing=0;
   var examples=new List<string>();
   Probe("-show_entries frame=pts,duration -of compact=p=0",line=>{
    if(!line.StartsWith("pts="))return;
    var fields=line.Split('|');long pts,dur;
    if(!long.TryParse(fields[0].Substring(4),out pts))throw new Exception("无效 PTS");
    c[20]=fields.Length>1&&fields[1].StartsWith("duration=")&&long.TryParse(fields[1].Substring(9),out dur)?F(dur*tick*1000):"";
    timestamps.Add(pts);
    if(n==0){first=start=pts;c[19]=c[20];}
    else{
     double ms=(pts-last)*(double)tick*1000,ratio=ms*(double)target/1000;
     min=Math.Min(min,ms);max=Math.Max(max,ms);
     double delta=ms-mean;mean+=delta/n;m2+=delta*(ms-mean);
     double key=Math.Round(ms,3);
     if(!hist.ContainsKey(key)&&hist.Count<2000)hist[key]=0;
     if(hist.ContainsKey(key))hist[key]++;
     string state=IntervalState((decimal)pts-last);
     if(ms==0)dup++;else if(ms<0)back++;else if(state=="短间隔")small++;else if(state!="正常"){large++;missing+=Math.Round(ratio)-1;}
     if(state!="正常"&&examples.Count<20)
      examples.Add(string.Format("第{0}帧  {1:F3}s  间隔 {2:F4}ms",n+1,(pts-first)*tick,ms));
     if((pts-start)*tick>=10){
      decimal fps=(n-block)*den/((pts-start)*num);
      trend.Add((double)fps);
      segments.Add(string.Format("{0:F3} – {1:F3} s    {2:F6} fps    {3}",(start-first)*tick,(pts-first)*tick,fps,Math.Abs(fps-target)>tol?"超出参考范围":""));
      start=pts;block=n;
     }
    }
    last=pts;if(++n%300==0)progress(n);
   },ct);
   firstPts=first;lastPts=last;
   int expected;bool mismatch=int.TryParse(c[9],out expected)&&expected>0&&expected!=n;
   c[9]=n.ToString();c[24]=string.Join(" / ",examples);
   if(n<2)throw new Exception("有效帧不足");
   int i=10;foreach(double val in new[]{min,mean,max,Math.Sqrt(Math.Max(0,m2/(n-1)))})c[i++]=val.ToString("F6");
   foreach(double val in new double[]{large,small,dup,back,missing})c[i++]=val.ToString();
   if(dup+back>0||last<=first){c[1]="待复核";c[8]="PTS 重复或倒退";return;}
   if(n-1>block){
    decimal fps=(n-1-block)*den/((last-start)*num);
    trend.Add((double)fps);
    segments.Add(string.Format("{0:F3} – {1:F3} s    {2:F6} fps    末段",(start-first)*tick,(last-first)*tick,fps));
   }
   decimal x=(n-1)*den,y=(last-first)*num;
   c[3]=F(x/y);c[4]=F(Math.Abs(x/y-target));
   var notes=new List<string>();
   if(!known)notes.Add("平均帧率未知");else if(bad)notes.Add("平均帧率超差");
   if(large+small>0)notes.Add("帧间隔异常");
   if(mismatch)notes.Add("帧数与元数据不符");
   bool fail=Math.Abs(x*1001-y*goal)>tol*y*1001;
   if(fail)notes.Insert(0,"PTS 帧率超差");
   c[1]=mismatch?"待复核":fail?"FAIL":notes.Count>0?"待复核":"PASS";
   c[8]=string.Join("，",notes);
  }catch(Exception e){c[1]=ct.IsCancellationRequested?"已取消":"错误";c[8]=ct.IsCancellationRequested?"":e.Message;}
  finally{var log=Log();c[25]=log.Length>32000?log.Substring(0,32000)+"…请在程序中查看完整日志":log;}
 }
}
class App:Form {
 DataGridView grid=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,RowHeadersVisible=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.AllCells,AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells};
 FlowLayoutPanel bar=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true};
 ComboBox target=new ComboBox{Width=110,DropDownStyle=ComboBoxStyle.DropDownList};
 NumericUpDown tol=Number(0.005m,0);
 CheckBox deep=new CheckBox{Text="逐帧检测",Checked=true,AutoSize=true};
 Label status=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Text="拖入视频或文件夹开始   ·   取消勾选逐帧检测即可快筛"};
 List<Result> results=new List<Result>();
 CancellationTokenSource job;
 Button stop;
 static NumericUpDown Number(decimal v,decimal low){return new NumericUpDown{Minimum=low,Maximum=1000,DecimalPlaces=5,Value=v,Increment=0.001m,Width=105};}
 Button Add(string name,EventHandler action){
  var b=new Button{Text=name,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(22,83,146),ForeColor=Color.White};
  b.Click+=action;bar.Controls.Add(b);return b;
 }
 public App(){
  Text="Tail2   /   录像帧率检测";Font=new Font("Microsoft YaHei UI",10);Size=new Size(1250,700);MinimumSize=new Size(800,500);
  StartPosition=FormStartPosition.CenterScreen;BackColor=Color.FromArgb(240,245,250);Padding=new Padding(16);
  var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4};
  foreach(int h in new[]{48,86,0,38})panel.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
  panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  Controls.Add(panel);
  panel.Controls.Add(new Label{Text="TAIL2    /    录像帧率检测",Font=new Font(Font.FontFamily,17,FontStyle.Bold),Dock=DockStyle.Fill,ForeColor=Color.FromArgb(19,49,78)});
  panel.Controls.Add(bar);panel.Controls.Add(grid);panel.Controls.Add(status);
  target.Items.Add("自动识别");
  foreach(var mode in Result.Modes)target.Items.Add(mode.ToString());
  target.SelectedIndex=0;
  bar.Controls.AddRange(new Control[]{new Label{Text="目标 FPS",AutoSize=true},target,new Label{Text="容差 ±",AutoSize=true},tol,deep});
  Add("添加视频",delegate{using(var d=new OpenFileDialog{Multiselect=true})if(d.ShowDialog()==DialogResult.OK)Import(d.FileNames);});
  Add("文件夹",delegate{using(var d=new FolderBrowserDialog())if(d.ShowDialog()==DialogResult.OK)Import(new[]{d.SelectedPath});});
  Add("开始检测",delegate{Start();});
  stop=Add("停止",delegate{job.Cancel();});stop.Enabled=false;
  Add("重测选中",delegate{if(grid.CurrentRow!=null)Start(grid.CurrentRow.Index);});
  Add("详情 / 图表",delegate{Details();});
  Add("导出逐帧 CSV",delegate{
   if(grid.CurrentRow==null){status.Text="请先选中一条检测结果";return;}
   SaveFrames(this,results[grid.CurrentRow.Index]);
  });
  Add("导出 Excel",delegate{using(var d=new SaveFileDialog{Filter="Excel|*.xlsx",FileName="Tail2_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+".xlsx"})
   if(results.Count>0&&d.ShowDialog()==DialogResult.OK)try{Export(d.FileName,results);status.Text="已保存到 "+d.FileName;}catch(Exception e){MessageBox.Show(e.Message);}});
  Add("清空",delegate{results.Clear();grid.Rows.Clear();status.Text="已清空";});
  grid.EnableHeadersVisualStyles=false;
  grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.AutoSize;
  grid.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{
   Font=new Font(Font,FontStyle.Bold),Padding=new Padding(6,8,6,8),
   BackColor=Color.FromArgb(219,233,248),ForeColor=Color.FromArgb(19,49,78),
   SelectionBackColor=Color.FromArgb(219,233,248),SelectionForeColor=Color.FromArgb(19,49,78),
   WrapMode=DataGridViewTriState.False};
  string[] labels={"视频文件","判定","文件平均 FPS","时间戳 FPS","绝对误差 (fps)","目标 FPS","容差 ± (fps)","检测模式","说明"};
  var tips=Result.Tips;
  var help=new ToolTip{InitialDelay=250,AutoPopDelay=15000};
  help.SetToolTip(target,tips[5]);help.SetToolTip(tol,tips[6]);help.SetToolTip(deep,tips[7]);
  help.SetToolTip(bar.Controls[0],tips[5]);help.SetToolTip(bar.Controls[2],tips[6]);
  FormClosed+=delegate{help.Dispose();};
  grid.CellToolTipTextNeeded+=(sender,e)=>{
   if(e.ColumnIndex>=0&&e.ColumnIndex<9)
    e.ToolTipText=e.RowIndex>=0&&e.RowIndex<results.Count?results[e.RowIndex].Tip(e.ColumnIndex):tips[e.ColumnIndex];
  };
  for(int j=0;j<labels.Length;j++){
   grid.Columns.Add(Result.headers[j],labels[j]);
   grid.Columns[j].SortMode=DataGridViewColumnSortMode.NotSortable;
   grid.Columns[j].HeaderCell.ToolTipText=tips[j];
  }
  var link=new DataGridViewLinkColumn{HeaderText="日志",Text="查看日志",UseColumnTextForLinkValue=true,TrackVisitedState=false,LinkColor=Color.DarkBlue};
  grid.Columns.Add(link);link.DisplayIndex=2;
  grid.CellContentClick+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex==9)Details(true,e.RowIndex);};
  grid.Columns[0].Frozen=true;grid.Columns[0].AutoSizeMode=DataGridViewAutoSizeColumnMode.None;grid.Columns[0].Width=165;
  grid.DefaultCellStyle.Padding=new Padding(5);grid.AlternatingRowsDefaultCellStyle.BackColor=Color.AliceBlue;
  grid.CellDoubleClick+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex!=9)Details(false,e.RowIndex);};
  AllowDrop=true;DragEnter+=(s,e)=>{if(job==null&&e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
  DragDrop+=(s,e)=>{if(job==null)Import((string[])e.Data.GetData(DataFormats.FileDrop));};
  FormClosing+=(s,e)=>{if(job!=null){job.Cancel();e.Cancel=true;}};
 }
 void Import(string[] paths){
  try{foreach(string path in paths){
   IEnumerable<string> files=new[]{path};
   if(Directory.Exists(path))files=Directory.EnumerateFiles(path,"*",SearchOption.AllDirectories).Where(f=>".mp4 .mov .mkv .avi .ts .mts .m2ts .m4v .webm .flv .mxf".Split(' ').Contains(Path.GetExtension(f).ToLowerInvariant()));
   foreach(string file in files){
    if(results.Any(z=>string.Equals(z.cells[23],file,StringComparison.OrdinalIgnoreCase)))continue;
    var r=new Result(file);results.Add(r);grid.Rows.Add(r.cells.Take(9).ToArray());
   }
  }}catch(Exception e){MessageBox.Show(e.Message);}
  status.Text="共 "+results.Count+" 个视频    ·    双击结果查看详情";
 }
 async void Start(int only=-1){
  if(results.Count==0){status.Text="请先添加视频";return;}
  decimal t=target.SelectedIndex<=0?0:Result.Modes[target.SelectedIndex-1];
  job=new CancellationTokenSource();var token=job.Token;
  foreach(Control b in bar.Controls)b.Enabled=b==stop;
  decimal a=tol.Value;bool full=deep.Checked;
  for(int i=0;i<results.Count;i++){
   if(only>=0&&only!=i)continue;
   results[i]=new Result(results[i].cells[23]);grid.Rows[i].SetValues(results[i].cells.Take(9).ToArray());grid.Rows[i].Cells[1].Style.ForeColor=Color.Black;
  }
  for(int i=0;i<results.Count&&!token.IsCancellationRequested;i++){
   if(only>=0&&only!=i)continue;
   var r=new Result(results[i].cells[23]);var row=grid.Rows[i];row.Cells[1].Value="检测中";
   string msg=string.Format("{0} / {1}    {2}    ",i+1,results.Count,r.cells[0]);status.Text=msg;
   IProgress<int> p=new Progress<int>(n=>status.Text=msg+n+" 帧");
   await Task.Run(()=>r.Run(t,a,full,token,p.Report));
   results[i]=r;row.SetValues(r.cells.Take(9).ToArray());
   for(int k=0;k<9;k++)row.Cells[k].ToolTipText=r.Tip(k);
   row.Cells[1].Style.ForeColor=r.cells[1]=="PASS"?Color.SeaGreen:r.cells[1]=="待复核"?Color.DarkOrange:r.cells[1]=="快筛通过"?Color.SteelBlue:Color.Firebrick;
  }
  status.Text=string.Join("     ",results.GroupBy(r=>r.cells[1]).Select(g=>g.Key+"  "+g.Count()))+"      ·    双击查看详情";
  job.Dispose();job=null;foreach(Control b in bar.Controls)b.Enabled=b!=stop;
 }
 void SaveFrames(Form owner,Result r){
  if(!r.HasFrames){MessageBox.Show(owner,"请勾选逐帧检测并完成检测后再导出。快筛没有逐帧数据。");return;}
  using(var d=new SaveFileDialog{FileName=r.cells[0]+".frames.csv",Filter="CSV 文件|*.csv",DefaultExt="csv"}){
   if(d.ShowDialog(owner)!=DialogResult.OK)return;
   if(!d.FileName.EndsWith(".csv",StringComparison.OrdinalIgnoreCase)){MessageBox.Show(owner,"请选择 .csv 文件名");return;}
   string path=d.FileName;
   using(var wait=new Form{Text="正在导出 "+r.cells[9]+" 帧",Size=new Size(380,96),ControlBox=false,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog}){
    wait.Controls.Add(new ProgressBar{Dock=DockStyle.Fill,Style=ProgressBarStyle.Marquee});
    Exception error=null;
    wait.Shown+=async delegate{
     try{await Task.Run(()=>r.WriteFrames(path));}catch(Exception ex){error=ex;}finally{wait.Close();}
    };
    wait.ShowDialog(owner);
    if(error!=null)MessageBox.Show(owner,error.Message);
    else status.Text="已导出 "+r.cells[9]+" 帧到 "+path;
   }
  }
 }
 void Details(bool showLog=false,int index=-1){
  if(index<0&&grid.CurrentRow==null)return;
  var r=results[index<0?grid.CurrentRow.Index:index];
  using(var f=new Form{Text=r.cells[0],Size=new Size(900,650),Font=Font,StartPosition=FormStartPosition.CenterParent}){
   var tabs=new TabControl{Dock=DockStyle.Fill};f.Controls.Add(tabs);
   tabs.TabPages.Add("检测数据");
   var table=new DataGridView{Dock=DockStyle.Fill,RowHeadersVisible=false,ReadOnly=true,AllowUserToAddRows=false,
    AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells,SelectionMode=DataGridViewSelectionMode.FullRowSelect,BackgroundColor=Color.White};
   table.EnableHeadersVisualStyles=false;
   table.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.AutoSize;
   table.ColumnHeadersDefaultCellStyle=grid.ColumnHeadersDefaultCellStyle.Clone();
   table.Columns.Add("name","参数（悬停查看公式）");table.Columns[0].Width=205;
   table.Columns.Add("value","检测值");table.Columns[1].AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;
   table.DefaultCellStyle.WrapMode=DataGridViewTriState.True;table.DefaultCellStyle.Padding=new Padding(4);
   table.AlternatingRowsDefaultCellStyle.BackColor=Color.AliceBlue;
   for(int i=0;i<Result.Tips.Length;i++){
    int j=table.Rows.Add(Result.headers[i],r.cells[i]);
    foreach(DataGridViewCell cell in table.Rows[j].Cells)cell.ToolTipText=r.Tip(i);
   }
   tabs.TabPages[0].Controls.Add(table);
   var csv=new Button{Dock=DockStyle.Bottom,Height=38,Text="导出逐帧 CSV  ·  每帧一行"};
   csv.Click+=delegate{SaveFrames(f,r);};f.Controls.Add(csv);
   tabs.TabPages.Add("检测日志");
   var page=tabs.TabPages[1];
   var save=new Button{Text="另存日志 (.txt)",Dock=DockStyle.Bottom,Height=36};
   save.Click+=delegate{
    using(var d=new SaveFileDialog{FileName=r.cells[0]+".log.txt",Filter="文本|*.txt"})
     if(d.ShowDialog(f)==DialogResult.OK)try{File.WriteAllText(d.FileName,r.Log(),Encoding.UTF8);}catch(Exception ex){MessageBox.Show(ex.Message);}
   };
   page.Controls.Add(new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Text=r.Log()});
   page.Controls.Add(save);
   foreach(bool trend in new[]{true,false}){
    var chart=new Chart{Dock=DockStyle.Fill};var area=chart.ChartAreas.Add("main");area.AxisY.IsStartedFromZero=false;
    area.AxisX.Title=trend?"约 10 秒一段，末段可能不足 10 秒":"帧间隔 ms（按出现次数取前 50 项）";area.AxisY.Title=trend?"FPS":"次数";
    var s=chart.Series.Add("data");s.ChartType=trend?SeriesChartType.Line:SeriesChartType.Column;s.BorderWidth=3;
    if(trend){s.MarkerStyle=MarkerStyle.Circle;foreach(var v in r.trend)s.Points.AddY(v);}
    else foreach(var kv in r.hist.OrderByDescending(k=>k.Value).Take(50).OrderBy(k=>k.Key))s.Points.AddXY(kv.Key.ToString(),kv.Value);
    tabs.TabPages.Add(trend?"分段帧率":"间隔分布");
    var tab=tabs.TabPages[tabs.TabCount-1];
    if(s.Points.Count==0){
     chart.Dispose();tab.Controls.Add(new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Text=r.Log()});continue;
    }
    chart.Titles.Add(r.cells[1]+"    目标 "+r.cells[5]+" ± "+r.cells[6]+" fps    PTS "+r.cells[3]+" fps");
    if(trend){
     double t=double.Parse(r.cells[5]),a=double.Parse(r.cells[6]);
     double lo=Math.Min(t-a,r.trend.Min()),hi=Math.Max(t+a,r.trend.Max()),pad=Math.Max(0.001,(hi-lo)*0.1);
     area.AxisY.Minimum=lo-pad;area.AxisY.Maximum=hi+pad;area.AxisY.LabelStyle.Format="0.######";
     area.AxisY.StripLines.Add(new StripLine{IntervalOffset=t-a,StripWidth=2*a,BackColor=Color.FromArgb(85,100,205,140)});
     area.AxisY.StripLines.Add(new StripLine{IntervalOffset=t,BorderWidth=2,BorderColor=Color.SeaGreen});
     for(int i=0;i<s.Points.Count;i++){
      s.Points[i].ToolTip="分段 FPS = 段内间隔数 ÷ 实际跨度（秒）\n"+r.segments[i];s.Points[i].MarkerColor=Math.Abs(r.trend[i]-t)>a?Color.Firebrick:Color.SeaGreen;
     }
     area.AxisX.Title="段号（约 10 秒一段）    绿色为目标范围，红点仅供排查";
    }else{
     s.ToolTip="间隔 = 相邻 PTS 差 × 时间基 × 1000\n#VALX ms   #VALY 次";area.AxisX.Interval=1;
     chart.Titles.Add("理论间隔 "+(1000/double.Parse(r.cells[5])).ToString("F4")+" ms    长间隔 "+r.cells[14]+"    短间隔 "+r.cells[15]);
    }
    tab.Controls.Add(chart);
   }
   if(showLog)tabs.SelectedIndex=1;
   f.ShowDialog(this);
  }
 }
 static void Write(ZipArchive z,string path,string body){using(var w=new StreamWriter(z.CreateEntry(path).Open()))w.Write(body);}
 static void Export(string path,List<Result> rows){
  using(var stream=File.Create(path))
  using(var z=new ZipArchive(stream,ZipArchiveMode.Create)){
   string ns="http://schemas.openxmlformats.org/",rel=ns+"officeDocument/2006/relationships",sheet=ns+"spreadsheetml/2006/main";
   Write(z,"[Content_Types].xml","<Types xmlns='"+ns+"package/2006/content-types'><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Override PartName='/xl/workbook.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml'/><Override PartName='/xl/worksheets/sheet1.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml'/></Types>");
   string root="<Relationships xmlns='"+ns+"package/2006/relationships'><Relationship Id='rId1' Type='"+rel+"/";
   Write(z,"_rels/.rels",root+"officeDocument' Target='xl/workbook.xml'/></Relationships>");
   Write(z,"xl/_rels/workbook.xml.rels",root+"worksheet' Target='worksheets/sheet1.xml'/></Relationships>");
   Write(z,"xl/workbook.xml","<workbook xmlns='"+sheet+"' xmlns:r='"+rel+"'><sheets><sheet name='Tail2' sheetId='1' r:id='rId1'/></sheets></workbook>");
   var xml=new StringBuilder("<worksheet xmlns='"+sheet+"'><sheetViews><sheetView workbookViewId='0'><pane ySplit='1' topLeftCell='A2' state='frozen'/></sheetView></sheetViews><cols><col min='1' max='1' width='36' customWidth='1'/><col min='2' max='25' width='19' customWidth='1'/></cols><sheetData>");
   foreach(var row in new[]{Result.headers}.Concat(rows.Select(r=>r.cells))){
    xml.Append("<row>");
    for(int i=0;i<row.Length;i++){
     decimal val;string a=row[i]??"";
     if(((i>=2&&i<=6)||(i>=9&&i<=20))&&decimal.TryParse(a,out val))xml.Append("<c><v>"+val.ToString(System.Globalization.CultureInfo.InvariantCulture)+"</v></c>");
     else xml.Append("<c t='inlineStr'><is><t>"+SecurityElement.Escape(a)+"</t></is></c>");
    }
    xml.Append("</row>");
   }
   Write(z,"xl/worksheets/sheet1.xml",xml.Append("</sheetData><autoFilter ref='A1:Z"+(rows.Count+1)+"'/></worksheet>").ToString());
  }
 }
 [STAThread]static void Main(string[] args){
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  if(args.Length>1&&(args[0]=="--test"||args[0]=="--test-auto")){
   using(var f=new App()){
    if(args[0]=="--test")f.target.SelectedIndex=1+Array.IndexOf(Result.Modes,30m);
    f.Import(args.Skip(1).ToArray());
    f.Start();while(f.job!=null){Application.DoEvents();Thread.Sleep(10);}
    Export("check.xlsx",f.results);File.WriteAllLines("check.txt",f.results.Select(r=>string.Join("|",r.cells.Take(10))));
   }return;
  }
  Application.Run(new App());
 }
}

