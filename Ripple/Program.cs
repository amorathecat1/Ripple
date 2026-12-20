using System.Net;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Windows.Media;
using Application=System.Windows.Forms.Application;
using Control=System.Windows.Forms.Control;
partial class Program {
 const string url="http://127.0.0.1:8750/";
 static string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RippleBot"),config=Path.Combine(home,"settings.json"),auth=Path.Combine(home,"login.dat");
 static Rules db=new();
 static Control ui=new();
 static MediaPlayer player=new();
 static string status="Offline",activity="Ready",code="";
 static void Open()=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
 static void Persist(){File.WriteAllText(config+".tmp",JsonSerializer.Serialize(db));File.Move(config+".tmp",config,true);}
 static readonly SoundPicker picker=new();
 static readonly HashSet<string> folders=new(StringComparer.OrdinalIgnoreCase);
 static int generation;
 static async void Trigger(Rule r){
  int stamp=++generation;
  try{
   if(db.mute)throw new Exception("Unmute first.");
   var path=r.random?await Task.Run(()=>picker.Pick(r)):r.file;
   if(stamp==generation)Play(path,r.volume);
  }catch(Exception e){if(stamp==generation)activity=e.Message;}
 }
 static void Play(string file,int volume){
  generation++;
  if(db.mute)throw new Exception("Unmute first.");
  if(!File.Exists(file))throw new Exception("Missing file. Check your sound folder.");
  player.Close();player.Open(new Uri(file));player.Volume=volume/100.0;player.Play();activity="Playing "+Path.GetFileName(file);
 }
 [STAThread] static void Main(){
  using var mutex=new Mutex(true,"Local\\RippleBot8750",out bool first);
  if(!first){Open();return;}
  try{
   Directory.CreateDirectory(home);
   if(File.Exists(config)&&!File.Exists(config+".pre03"))File.Copy(config,config+".pre03");
   if(File.Exists(config))db=JsonSerializer.Deserialize<Rules>(File.ReadAllText(config))!;
   else{
    db.folder=Path.Combine(home,"Sounds");Directory.CreateDirectory(db.folder);
    var demo=Path.Combine(db.folder,"Chime.wav");
    using(var f=File.Create(demo))typeof(Program).Assembly.GetManifestResourceStream("Ripple.Chime.wav")!.CopyTo(f);
    db.Save("",new("!ping",demo));db.Save("",new("!time","","Local time is {time}"));Persist();
   }
   using var server=new HttpListener();server.Prefixes.Add(url);server.Start();
   ui.CreateControl();_=ui.Handle;
   player.MediaFailed+=(_,e)=>activity="Playback failed. Try another WAV or MP3.";
   var menu=new ContextMenuStrip();
   menu.Items.Add("Open dashboard",null,(_,_)=>Open());
   menu.Items.Add("Stop sound",null,(_,_)=>player.Close());
   menu.Items.Add("Exit Ripple",null,(_,_)=>Application.Exit());
   using var icon=new NotifyIcon{Icon=System.Drawing.SystemIcons.Application,Visible=true,Text="Ripple • Twitch bot",ContextMenuStrip=menu};
   icon.DoubleClick+=(_,_)=>Open();
   var html=new StreamReader(typeof(Program).Assembly.GetManifestResourceStream("Ripple.index.html")!).ReadToEnd();
   _=Task.Run(async()=>{while(server.IsListening){var c=await server.GetContextAsync();_=Handle(c,html);}});
   ui.BeginInvoke(new Action(()=>{if(File.Exists(auth))Start(false);Open();}));
   Application.Run();
  }catch(Exception ex){MessageBox.Show(ex.Message,"Ripple startup");}
 }
 static async Task Handle(HttpListenerContext c,string html){
  using var res=c.Response;var req=c.Request;
  try{
   if(req.Headers["Host"]!="127.0.0.1:8750"){res.StatusCode=403;return;}
   res.Headers["Cache-Control"]="no-store";res.Headers["X-Frame-Options"]="DENY";
   res.Headers["Content-Security-Policy"]="default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'";
   string content;
   if(req.HttpMethod=="GET"&&req.RawUrl=="/"){res.ContentType="text/html; charset=utf-8";content=html;}
   else{
    if(req.HttpMethod!="POST"||req.Headers["Origin"]!=url.TrimEnd('/')||req.Headers["X-Ripple"]!="1"||req.ContentLength64 is <0 or >2097152){res.StatusCode=403;return;}
    res.ContentType="application/json";
    try{
     var data=JsonSerializer.Deserialize<JsonElement>(await new StreamReader(req.InputStream).ReadToEndAsync());
     content=await ui.InvokeAsync(()=>JsonSerializer.Serialize(Api(req.RawUrl!,data)));
    }catch(Exception e){content=JsonSerializer.Serialize(new{error=e.Message});}
   }
   var bytes=Encoding.UTF8.GetBytes(content);res.ContentLength64=bytes.Length;await res.OutputStream.WriteAsync(bytes);
  }catch{}
 }
 static HashSet<string> scanned=new();
 static object Api(string path,JsonElement d){
  string Get(string k)=>d.GetProperty(k).GetString()!;
  bool FolderAllowed(string f)=>folders.Contains(f)||db.items.Any(x=>x.random&&x.file==f);
  bool Known(string f)=>scanned.Contains(f)||db.items.Any(x=>x.file==f);
  switch(path){
   case "/guide":return Renderer.Guide;
   case "/preview":
    var sample=Renderer.Render(Get("reply"),Get("user"),Get("args"),db.channel);
    if(d.GetProperty("rank").GetInt32()<Renderer.Rank(Get("role")))return new Output(sample.text,"This viewer lacks permission.");
    return sample;
   case "/batch":
    var batch=d.GetProperty("rules").Deserialize<Rule[]>()!;
    if(batch.Any(x=>!scanned.Contains(x.file)||!File.Exists(x.file)))throw new Exception("A file is unavailable. Rescan the folder.");
    db.Batch(batch,Persist);break;
   case "/state":return new{db,status,activity,code};
   case "/folder":
   case "/pick":
    using(var dlg=new FolderBrowserDialog{InitialDirectory=db.folder,ShowNewFolderButton=false}){
     using var owner=new Form{TopMost=true,Opacity=0,ShowInTaskbar=false};owner.Show();
     if(dlg.ShowDialog(owner)==DialogResult.OK){if(path=="/folder"){folders.Add(dlg.SelectedPath);return dlg.SelectedPath;}
      db.folder=dlg.SelectedPath;scanned.Clear();Persist();}
    }if(path=="/folder")return "";break;
   case "/manage":
    db.Manage(d.GetProperty("original").Deserialize<Rule[]>()!,d.GetProperty("updated").Deserialize<Rule[]>()!,()=>{
     File.Copy(config,config+".before-bulk",true);Persist();
    });break;
   case "/shuffle":
    var sampleRule=d.GetProperty("rule").Deserialize<Rule>()!;
    if(!sampleRule.random||!FolderAllowed(sampleRule.file))throw new Exception("Choose a folder first.");
    if(db.mute)throw new Exception("Unmute first.");
    activity="Choosing sound…";Trigger(sampleRule);break;
   case "/scan":
    scanned=Directory.EnumerateFiles(db.folder).Where(f=>Path.GetExtension(f).ToLowerInvariant() is ".mp3" or ".wav").ToHashSet();
    return scanned.Order().ToArray();
   case "/test":if(Known(Get("file")))Play(Get("file"),d.GetProperty("volume").GetInt32());break;
   case "/stop":generation++;player.Close();activity="Stopped";break;
   case "/mute":db.mute=!db.mute;if(db.mute){generation++;player.Close();}Persist();break;
   case "/save":
    var r=d.GetProperty("rule").Deserialize<Rule>()!;
    if(r.random?!FolderAllowed(r.file):r.file!=""&&!Known(r.file))throw new Exception("Scan folder again.");
    db.Save(Get("old"),r);Persist();break;
   case "/remove":db.items.RemoveAll(x=>x.cmd==Get("cmd"));Persist();break;
   case "/simulate":return db.Run(Get("msg"),"tester",0,Trigger,out _);
   case "/connect":
    if(!System.Text.RegularExpressions.Regex.IsMatch(Get("channel"),"^[a-z0-9_]{1,25}$")||!System.Text.RegularExpressions.Regex.IsMatch(Get("client"),"^[a-zA-Z0-9]{10,64}$"))throw new Exception("Check channel login and public Client ID.");
    Disconnect();db.channel=Get("channel");db.client=Get("client");Persist();Start(true);break;
   case "/disconnect":Disconnect();break;
  }return true;
 }
}
