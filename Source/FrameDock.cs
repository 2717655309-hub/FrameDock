using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

[assembly:System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly:System.Reflection.AssemblyProduct("FrameDock")]
[assembly:System.Reflection.AssemblyTitle("FrameDock")]
class Job {
 public int mode;
 public string input,folder,format,setting,result;
 public volatile bool stop;
 public Action<int> progress = n=>{};
 static string Q(string p){return "\""+p+"\"";}
 static string Natural(string s){return Regex.Replace(s,@"\d+",m=>m.Value.PadLeft(32,'0'));}
 public string Run(string tool,string args,double seconds=0,string[] frames=null){
  var exe=Path.DirectorySeparatorChar=='/'?"/usr/bin/"+tool:Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"bin",tool+".exe");
  var info=new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
  using(var p=Process.Start(info)){
   var err=p.StandardError.ReadToEndAsync();
   var output=new StringBuilder();
   var reader=Task.Run(()=>{string line;while((line=p.StandardOutput.ReadLine())!=null){
    if(tool=="ffprobe")output.AppendLine(line);
    long t;
    if(seconds>0 && line.StartsWith("out_time_us=")&&long.TryParse(line.Substring(12),out t))progress((int)Math.Max(0,Math.Min(99,t/10000.0/seconds)));
   }});
   var writer=Task.Run(()=>{try{if(frames!=null)foreach(var f in frames){
    if(stop)break;
    using(var stream=File.OpenRead(f))stream.CopyTo(p.StandardInput.BaseStream);
   }}finally{p.StandardInput.Close();}});
   while(!p.WaitForExit(120))if(stop){try{p.Kill();}catch{}}
   reader.Wait();
   if(stop)throw new Exception("任务已取消，未完成的文件请勿使用。");
   if(p.ExitCode!=0)throw new Exception(err.Result.Trim()+"\r\n请检查输入格式、音轨和磁盘空间。");
   writer.GetAwaiter().GetResult();
   return output.ToString().Trim();
  }
 }
 public string Execute(){
  if(mode==5)return Run("ffprobe","-v error -show_entries format=duration,bit_rate,size,format_name:stream=codec_name,codec_type,width,height,pix_fmt,avg_frame_rate,sample_rate,channels -of default "+Q(input))
  .Replace("duration=","时长 (秒)  ").Replace("bit_rate=","码率 (bit/s)  ").Replace("avg_frame_rate=","平均帧率  ").Replace("codec_name=","编码  ").Replace("width=","宽  ").Replace("height=","高  ").Replace("pix_fmt=","像素格式  ").Replace("size=","大小 (字节)  ");
  double sec=0;string[] files=null;
  string src="-i "+Q(input),opt="",name="output";
  if(mode==0){
   files=Directory.GetFiles(input).Where(f=>Path.GetExtension(f).Equals(".png",StringComparison.OrdinalIgnoreCase)).OrderBy(Natural,StringComparer.OrdinalIgnoreCase).ThenBy(f=>f).ToArray();
   if(files.Length==0)throw new Exception("所选文件夹内没有 PNG 图片。");
   double fps;
   if(!double.TryParse(format,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out fps)||fps<1||fps>240)throw new Exception("帧率请输入 1 到 240 之间的数字。");
   sec=files.Length/fps;
   src="-f image2pipe -framerate "+format+" -c:v png -i pipe:0";
   if(setting!="原始尺寸"){
    if(!Regex.IsMatch(setting,@"^[1-9][0-9]{1,3}x[1-9][0-9]{1,3}$"))throw new Exception("尺寸示例 1920x1080，使用小写 x。");
    string wh=setting.Replace('x',':');
    opt="-vf format=rgba,scale="+wh+":force_original_aspect_ratio=decrease,pad="+wh+":(ow-iw)/2:(oh-ih)/2:color=black@0,format=argb ";
   }
   opt+="-c:v qtrle -pix_fmt argb";name="Alpha.mov";
  }else{
   double.TryParse(Run("ffprobe","-v error -show_entries format=duration -of csv=p=0 "+Q(input)),NumberStyles.Float,CultureInfo.InvariantCulture,out sec);
   if(mode==1){
    opt="-map 0:V:0 -an "+(setting=="全部帧"?"-fps_mode passthrough":"-vf fps="+setting)+(format=="JPG"?" -q:v 2":"");
    name="Frame_%06d."+format.ToLowerInvariant();
   }else if(mode==3){
    opt="-map 0:a:0 -vn "+(format=="MP3"?"-c:a libmp3lame -b:a 256k -ac 2":format=="WAV"?"-c:a pcm_s24le":"-c:a aac -b:a 192k");
    name="Audio."+format.ToLowerInvariant();
   }else{
    opt="-map 0:V:0 -map 0:a:0? -vf pad=ceil(iw/2)*2:ceil(ih/2)*2 -pix_fmt yuv420p -c:v libx264 -preset fast -c:a aac -b:a 128k ";
    if(mode==4 && format=="目标大小 (MB)"){
     int mb;
     if(!int.TryParse(setting,out mb)||mb<1||sec<=0)throw new Exception("请输入正整数 MB，且源视频须有可读取的时长。");
     double rate=Math.Floor(mb*7800.0/sec-128);
     if(rate<100)throw new Exception("目标太小，请增大 MB 数值。");
     opt+="-b:v "+rate.ToString("0",CultureInfo.InvariantCulture)+"k";
    }else opt+="-crf "+(mode==2?"18":format=="画质优先"?"21":format=="体积优先"?"30":"25");
    name=mode==4?"Compressed.mp4":"Video."+format.ToLowerInvariant();
    if(name.EndsWith("mp4"))opt+=" -movflags +faststart";
   }
  }
  if(stop)throw new Exception("已取消");
  result=Path.Combine(folder,"FrameDock_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+"_"+Guid.NewGuid().ToString("N").Substring(0,5));
  Directory.CreateDirectory(result);
  Run("ffmpeg","-hide_banner -nostdin -n -loglevel error -progress pipe:1 "+src+" "+opt+" "+Q(Path.Combine(result,name)),sec,files);
  if(!Directory.EnumerateFiles(result).Any())throw new Exception("没有生成文件。");
  return "已完成    "+(files==null?name:files.Length+" 帧   ·   Alpha.mov");
 }
}

class DockForm:Form{
 static Color C(string s){return Color.FromArgb(255,Convert.ToInt32(s.Substring(0,2),16),Convert.ToInt32(s.Substring(2,2),16),Convert.ToInt32(s.Substring(4,2),16));}
 Color bg=C("15181F"),tile=C("232832"),mint=C("74E6C2"),muted=C("AEB8C8");
 string[] titles={"透明 MOV 合成","导出序列帧","视频转码","提取音频","压缩视频","媒体信息"};
 string[] notes={"按文件名数字排序，每张 PNG 对应一帧。尺寸可手动输入。","按原视频逐帧导出，或按每秒张数采样。长视频会占用大量空间。","H.264 视频  /  AAC 音频    ·    输出为不透明视频","提取第一条音轨，保留原始时长。","输出 MP4。目标大小采用单次编码估算，实际大小可能有偏差。","读取视频与音频参数，无需导出文件。"};
 string[] formats={"24|25|30|50|60|23.976|29.97","PNG|JPG","MP4|MOV|MKV","MP3|WAV|M4A","均衡|画质优先|体积优先|目标大小 (MB)",""};
 Button[] nav=new Button[6];
 Label heading,note,source,output,l1,l2,status,bar;
 Button pick,choose,run,show;
 ComboBox a,b;
 TextBox report;
 int mode;Job active;string path="",dest="",last="";
 T Add<T>(T c,int x,int y,int w,int h,string text,int size=10,bool bold=false)where T:Control{
  c.SetBounds(x,y,w,h);c.Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular);c.Text=text;c.ForeColor=Color.White;c.BackColor=bg;Controls.Add(c);return c;
 }
 Label L(int x,int y,int w,int h,string t,int s=10,bool bold=false){
  var l=Add(new Label{TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false},x,y,w,h,t,s,bold);if(!bold)l.ForeColor=muted;return l;
 }
 Button Btn(int x,int y,int w,int h,string t,Action click){
  var c=Add(new Button{FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand},x,y,w,h,t);c.FlatAppearance.BorderSize=0;c.BackColor=tile;c.Click+=(s,e)=>click();return c;
 }
 ComboBox Box(int x){
  var c=Add(new ComboBox{FlatStyle=FlatStyle.Flat},x,307,290,36,"",12);c.BackColor=tile;return c;
 }
 public DockForm(){
  try{using(var stream=typeof(DockForm).Assembly.GetManifestResourceStream("Window.ico"))using(var icon=new Icon(stream,32,32)){this.Icon=(Icon)icon.Clone();ShowIcon=true;}}catch(Exception ex){Note("Icon: "+ex.Message);}
  Text="FrameDock v1.0.0";ClientSize=new Size(894,564);BackColor=bg;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
  L(22,20,194,48,"FrameDock",20,true).ForeColor=mint;
  L(25,70,180,24,"MEDIA  TOOLS",9);
  for(int i=0;i<6;i++){int n=i;nav[i]=Btn(17,120+i*53,182,44,"    0"+(i+1)+"     "+titles[i],()=>Switch(n));nav[i].TextAlign=ContentAlignment.MiddleLeft;}
  L(26,506,168,26,"v1.0.0    ·    本地处理",9);
  L(217,24,1,510,"").BackColor=tile;
  heading=L(252,22,600,48,"",20,true);note=L(254,74,618,30,"");
  pick=Btn(254,120,606,105,"",Pick);pick.Font=new Font("Microsoft YaHei UI",13,FontStyle.Bold);
  source=L(254,230,606,32,"");
  l1=L(254,269,290,30,"");l2=L(570,269,290,30,"");a=Box(254);b=Box(570);
  a.SelectedIndexChanged+=(s,e)=>Options();
  choose=Btn(254,366,128,38,"输出位置",()=>{string d=Folder();if(d!=null){dest=d;output.Text=d;}});
  output=L(395,366,465,38,"");
  bar=L(254,436,0,4,"");bar.BackColor=mint;
  status=L(254,445,605,32,"");
  show=Btn(254,488,148,48,"打开结果目录",()=>{if(Directory.Exists(last))Process.Start("explorer.exe", "\""+last+"\"");});
  run=Btn(640,488,220,48,"开始处理",Start);run.BackColor=mint;run.ForeColor=bg;
  report=Add(new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BorderStyle=BorderStyle.None},254,270,606,207,"");report.BackColor=tile;
  try{AllowDrop=true;}catch{pick.Text="点击选择素材";}DragEnter+=(s,e)=>{if(active==null&&e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
  DragDrop+=(s,e)=>{if(active==null)SetPath(((string[])e.Data.GetData(DataFormats.FileDrop))[0]);};
  FormClosing+=(s,e)=>{if(active!=null){active.stop=true;e.Cancel=true;}};
  Switch(0);
 }
 void Switch(int n){
  if(active!=null)return;
  mode=n;
  for(int i=0;i<6;i++){nav[i].BackColor=i==n?C("203C39"):bg;nav[i].ForeColor=i==n?mint:muted;}
  heading.Text=titles[n];note.Text=notes[n];pick.Text=n==0?"＋   点击选择或拖入 PNG 文件夹":"＋   点击选择或拖入一个视频文件";
  source.Text="尚未选择素材";path=dest="";output.Text="默认在输入目录新建文件夹";report.Clear();report.Visible=n==5;
  foreach(Control c in new Control[]{choose,output,a,l1,status})c.Visible=n!=5;
  a.Items.Clear();a.DropDownStyle=n==0?ComboBoxStyle.DropDown:ComboBoxStyle.DropDownList;a.Items.AddRange(formats[n].Split('|'));a.SelectedIndex=0;
  l1.Text=n==0?"帧率   /   FPS":n==4?"压缩模式":"输出格式";
  Options();show.Visible=false;bar.Width=0;status.Text="等待选择素材";run.Text=n==5?"读取信息":"开始处理";
 }
 void Options(){
  bool target=mode==4&&a.SelectedIndex==3;
  b.Visible=l2.Visible=mode<2||target;l2.Text=mode==0?"分辨率   /   宽 x 高":target?"目标大小   /   MB":"采样方式   /   张每秒";
  b.Items.Clear();b.DropDownStyle=mode==1?ComboBoxStyle.DropDownList:ComboBoxStyle.DropDown;
  b.Items.AddRange((mode==0?"原始尺寸|1920x1080|1080x1920|3840x2160|1280x720":target?"50|100|200":"全部帧|1|2|5|10|12|24").Split('|'));b.SelectedIndex=0;
 }
 string Folder(){using(var d=new FolderBrowserDialog()){return d.ShowDialog()==DialogResult.OK?d.SelectedPath:null;}}
 void Pick(){
  if(mode==0)SetPath(Folder());
  else using(var d=new OpenFileDialog()){if(d.ShowDialog()==DialogResult.OK)SetPath(d.FileName);}
 }
 void SetPath(string p){
  if(p==null)return;
  if(!(mode==0?Directory.Exists(p):File.Exists(p))){MessageBox.Show(mode==0?"请拖入文件夹":"请拖入单个文件");return;}
  path=p;source.Text=p;report.Clear();bar.Width=0;status.Text="准备就绪";show.Visible=false;
 }
 async void Start(){
  if(active==null && !Components.Ensure(this))return;
  if(active!=null){active.stop=true;run.Text="正在取消…";return;}
  if(path==""){Pick();if(path=="")return;}
  var j=new Job{mode=mode,input=path,folder=dest!=""?dest:mode==0?path:Path.GetDirectoryName(path),format=a.Text.Trim(),setting=b.Text.Trim()};
  active=j;run.Text="取消任务";show.Visible=false;status.Text="处理中…";bar.Width=0;report.Clear();
  pick.Enabled=choose.Enabled=a.Enabled=b.Enabled=false;
  j.progress=n=>BeginInvoke((Action)(()=>{if(active==j){bar.Width=606*n/100;status.Text="正在处理    "+n+" %";}}));
  try{
   string r=await Task.Run(()=>j.Execute());
   if(mode==5)report.Text=r;
   else{status.Text=r;bar.Width=606;last=j.result;show.Visible=true;}
  }catch(Exception e){status.Text="任务未完成";if(!j.stop)MessageBox.Show(e.Message,"FrameDock");}
  finally{active=null;run.Text=mode==5?"读取信息":"开始处理";pick.Enabled=choose.Enabled=a.Enabled=b.Enabled=true;}
 }
 static string log;
 static void Note(string msg){
  try{File.AppendAllText(log,DateTime.Now.ToString("HH:mm:ss")+"  "+msg+Environment.NewLine,Encoding.UTF8);}catch{}
 }
 static void Fail(Exception e){
  Note(e.ToString());
  MessageBox.Show(e.GetType().Name+"\r\n"+e.Message+"\r\n\r\n诊断日志位置（如可写）\r\n"+log,"FrameDock v1.0.0");
 }
 [STAThread]static void Main(){
  try{
   log=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FrameDock-start.log");
   Note("FrameDock v1.0.0    "+Environment.Version);
   Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
   Application.ThreadException+=(s,e)=>Fail(e.Exception);
   StartUI();
  }catch(Exception e){Fail(e);}
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static void StartUI(){
  Note("Creating window");
  using(var form=new DockForm()){
   form.Shown+=(s,e)=>{
    Note("Window shown");
    Components.Ensure(form);
   };
   Application.Run(form);
  }
 }
}

static class Components {
 public const string URL="https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip";
 const string Digest="b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd";
 static readonly string[] names={"ffmpeg.exe","ffprobe.exe","README.txt","LICENSE"};
 static readonly string[] hashes={"ed8f66cb877087a96f5bbb40a2944f0e764f2ad8870d5cb647360d912e62bc07","df0199f606faa88e9ad192732a7c3987acfb647663534c297772e17730611a08"};
 public static readonly string Bin=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"bin");
 public static bool Ready(string bin){
  return names.Take(2).All(n=>File.Exists(Path.Combine(bin,n))&&new FileInfo(Path.Combine(bin,n)).Length>0);
 }
 public static bool Ensure(Form owner){
  if(Ready(Bin))return true;
  using(var d=new SetupDialog())d.ShowDialog(owner);
  return Ready(Bin);
 }
 static string Hash(string file){
  using(var h=System.Security.Cryptography.SHA256.Create())
  using(var f=File.OpenRead(file))return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();
 }
 public static void Download(string dest,System.Threading.CancellationToken token,Action<int,string> report){
  var r=(System.Net.HttpWebRequest)System.Net.WebRequest.Create(URL);
  r.Timeout=30000;r.ReadWriteTimeout=45000;r.AllowAutoRedirect=false;
  using(token.Register(r.Abort))
  using(var response=r.GetResponse())
  using(var src=response.GetResponseStream())
  using(var output=File.Create(dest)){
   byte[] buf=new byte[131072];int n;long sum=0;int prev=-1;
   while((n=src.Read(buf,0,buf.Length))>0){
    token.ThrowIfCancellationRequested();sum+=n;
    if(sum>119467219)throw new IOException("下载包大小不符。请使用指定版本。");
    output.Write(buf,0,n);
    int pct=(int)(sum*90/119467219);
    if(prev!=pct){report(pct,"正在下载    "+(sum/1048576.0).ToString("F1")+" / 114 MiB");prev=pct;}
   }
  }
 }
 public static void Install(string src,string bin,System.Threading.CancellationToken token,Action<int,string> report){
  Directory.CreateDirectory(bin);
  var tmp=Path.Combine(bin,"stage-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tmp);
  bool cleanup=true;
  try{
   report(91,"正在校验组件…");
   if(Directory.Exists(src)){
    foreach(var name in names){
     var f=Path.Combine(src,name);
     if(File.Exists(f))File.Copy(f,Path.Combine(tmp,name));
    }
   }else{
    if(Hash(src)!=Digest)throw new InvalidDataException("ZIP 校验失败。请选择原版 FFmpeg 9.1 Essentials ZIP，或重新下载。");
    using(var f=File.OpenRead(src))
    using(var zip=new System.IO.Compression.ZipArchive(f,System.IO.Compression.ZipArchiveMode.Read)){
     foreach(var name in names){
      token.ThrowIfCancellationRequested();
      var item=zip.GetEntry("ffmpeg-9.1-essentials_build/"+(name.EndsWith(".exe")?"bin/":"")+name);
      using(var s=item.Open())using(var o=File.Create(Path.Combine(tmp,name)))s.CopyTo(o);
     }
    }
   }
   report(97,"正在核对 FFmpeg 和 FFprobe…");
   for(int i=0;i<2;i++){
    var p=Path.Combine(tmp,names[i]);
    if(!File.Exists(p)||Hash(p)!=hashes[i])throw new InvalidDataException("未找到匹配的 "+names[i]+"。请选择原离线版的 bin 文件夹或指定 ZIP。");
   }
   token.ThrowIfCancellationRequested();
   var moved=new System.Collections.Generic.List<string>();
   var added=new System.Collections.Generic.List<string>();
   try{
    foreach(var n in names){
     if(!File.Exists(Path.Combine(tmp,n)))continue;
     var dest=Path.Combine(bin,n);
     if(File.Exists(dest)){File.Move(dest,Path.Combine(tmp,n+".old"));moved.Add(n);}
     File.Move(Path.Combine(tmp,n),dest);added.Add(n);
    }
   }catch{
    cleanup=false;
    foreach(var n in added)File.Delete(Path.Combine(bin,n));
    foreach(var n in moved)File.Move(Path.Combine(tmp,n+".old"),Path.Combine(bin,n));
    cleanup=true;throw;
   }
  }finally{if(cleanup)try{Directory.Delete(tmp,true);}catch{}}
 }
}

class SetupDialog:Form{
 System.Threading.CancellationTokenSource cancel;
 Label state;
 ProgressBar bar;
 Button online,local,archive,skip;
 Button Make(string title,int x,int w,Action fn){
  var b=new Button{Text=title,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(43,51,63),Cursor=Cursors.Hand};
  b.FlatAppearance.BorderSize=0;b.SetBounds(x,213,w,42);b.Click+=(s,e)=>fn();Controls.Add(b);return b;
 }
 Label Line(string t,int y,int h){
  var l=new Label{Text=t,AutoEllipsis=true};l.SetBounds(24,y,528,h);Controls.Add(l);return l;
 }
 public SetupDialog(){
  Text="FrameDock v1.0.0   /   视频组件";StartPosition=FormStartPosition.CenterParent;
  Font=new Font("Microsoft YaHei UI",10);FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
  ShowInTaskbar=false;BackColor=Color.FromArgb(21,24,31);ForeColor=Color.White;ClientSize=new Size(580,326);
  var mint=Color.FromArgb(116,230,194);
  var head=Line("首次使用，准备视频组件",19,38);head.ForeColor=mint;head.Font=new Font(Font.FontFamily,16,FontStyle.Bold);
  Line("FrameDock 需要 FFmpeg 和 FFprobe 才能处理素材。\r\n从 www.gyan.dev 下载约 114 MiB，校验后安装到本目录的 bin。\r\n已有旧版？选择旧版 bin 文件夹即可离线导入。",64,76);
  bar=new ProgressBar();bar.SetBounds(24,145,530,7);Controls.Add(bar);
  state=Line("只需配置一次，素材始终在本机处理。",161,50);
  online=Make("下载并安装",24,156,()=>Begin(null));online.BackColor=mint;online.ForeColor=BackColor;
  local=Make("选择旧版 bin",190,134,()=>{using(var d=new FolderBrowserDialog())if(d.ShowDialog(this)==DialogResult.OK)Begin(d.SelectedPath);});
  archive=Make("导入 ZIP",334,108,()=>{using(var d=new OpenFileDialog{Filter="FFmpeg ZIP|*.zip"})if(d.ShowDialog(this)==DialogResult.OK)Begin(d.FileName);});
  skip=Make("稍后",452,102,()=>{if(cancel!=null)cancel.Cancel();else Close();});
  var link=new LinkLabel{Text="下载慢？用浏览器获取 FFmpeg 9.1 压缩包",LinkColor=mint};
  link.SetBounds(24,277,516,30);Controls.Add(link);
  link.LinkClicked+=(s,e)=>Process.Start(new ProcessStartInfo(Components.URL){UseShellExecute=true});
  FormClosing+=(s,e)=>{if(cancel!=null){cancel.Cancel();e.Cancel=true;}};
 }
 async void Begin(string source){
  if(cancel!=null)return;
  var c=cancel=new System.Threading.CancellationTokenSource();
  online.Enabled=local.Enabled=archive.Enabled=false;skip.Text="取消";bar.Value=0;
  state.Text=source==null?"正在连接 www.gyan.dev…":"正在读取本地组件…";
  string temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".zip");
  Action<int,string> report=(p,t)=>BeginInvoke((Action)(()=>{if(cancel==c){bar.Value=p;state.Text=t;}}));
  bool done=false;
  try{
   await Task.Run(()=>{
    if(source==null)Components.Download(temp,c.Token,report);
    Components.Install(source??temp,Components.Bin,c.Token,report);
   });
   done=Components.Ready(Components.Bin);
  }catch(Exception ex){
   bar.Value=0;state.Text=c.IsCancellationRequested?"已取消，可重新选择。":"配置失败，可重试或导入本地组件。";
   if(!c.IsCancellationRequested)MessageBox.Show(this,ex.Message+"\r\n请确认目录可写、空间充足，或改用本地导入。","组件配置未完成");
  }finally{
   try{File.Delete(temp);}catch{}
   cancel=null;c.Dispose();online.Enabled=local.Enabled=archive.Enabled=true;skip.Text="稍后";
  }
  if(done){bar.Value=100;DialogResult=DialogResult.OK;Close();}
 }
}
