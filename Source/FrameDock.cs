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
  Text="FrameDock   /   1.0";ClientSize=new Size(894,564);BackColor=bg;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
  L(22,20,194,48,"FrameDock",20,true).ForeColor=mint;
  L(25,70,180,24,"MEDIA  TOOLS",9);
  for(int i=0;i<6;i++){int n=i;nav[i]=Btn(17,120+i*53,182,44,"    0"+(i+1)+"     "+titles[i],()=>Switch(n));nav[i].TextAlign=ContentAlignment.MiddleLeft;}
  L(26,506,168,26,"v1.0    ·    本地处理",9);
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
  MessageBox.Show(e.GetType().Name+"\r\n"+e.Message+"\r\n\r\n诊断日志位置（如可写）\r\n"+log,"FrameDock 1.0");
 }
 [STAThread]static void Main(){
  try{
   log=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FrameDock-start.log");
   Note("FrameDock 1.0    "+Environment.Version);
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
    string bin=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"bin");
    if(!File.Exists(Path.Combine(bin,"ffmpeg.exe"))||!File.Exists(Path.Combine(bin,"ffprobe.exe")))
      MessageBox.Show("窗口已启动。请把新版 EXE 放在解压后的 FrameDock 文件夹内，与 bin 文件夹并排，然后重新打开。","未找到视频组件");
   };
   Application.Run(form);
  }
 }
}
