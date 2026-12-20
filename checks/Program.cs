var db=new Rules();
db.Save("",new Rule("!ping","chime.wav"));
db.Save("",new Rule("!time","","{user} {time}"));
db.Save("",new Rule("!mod","a",role:"Mods"));
int hits=0;
string Run(string cmd,string user="a",int role=0)=>db.Run(cmd,user,role,r=>hits++,out _);
if(Run("!mod")!="Permission denied"||Run("!mod","b",2)!="Playing !mod"||Run("!PING arg")!="Playing !ping"||!Run("!ping","b").StartsWith("Cooldown")||!Run("!time").StartsWith("a ")||hits!=2)throw new Exception();
db.Save("",new Rule("!solo","a",delay:0));
Run("!solo");Run("!solo");Run("!solo","b");if(hits!=4)throw new Exception();
db.mute=true;if(Run("!ping")!="Muted")throw new Exception();
Console.WriteLine("Rules passed");
var legacy=System.Text.Json.JsonSerializer.Deserialize<Rules>("""{"channel":"demo","client":"oldclient","folder":"sounds","items":[{"cmd":"!time","file":"","reply":"Local time is {time}","volume":50,"delay":10,"personal":20,"role":"Everyone","enabled":true}]}""")!;
var batch=Enumerable.Range(0,45).Select(i=>new Rule("!s"+i,"test"+i+".mp3")).ToArray();
legacy.Batch(batch,()=>{});
try{legacy.Batch([new("!test","foo"),batch[2]],()=>{});}catch{}
if(legacy.items.Count!=46||legacy.client!="oldclient"||legacy.items[0].reply!="Local time is {time}")throw new Exception();
foreach(var x in Renderer.Guide)if(Renderer.Render(x.token,"Alice","@Bob hello","demo").warning!="")throw new Exception(x.token);
if(Renderer.Render("{unknown}","a","","").warning==""||Renderer.Render("{target}","a","","").warning=="")throw new Exception();
var hug=new Rule("!hug","","{user} hugs {target} {2} {channel}");
legacy.Save("",hug);
for(int i=0;i<10;i++)Renderer.Render(hug.reply,"Alice","@Bob today","demo");
if(legacy.Run("!hug @Bob today","Alice",0,x=>{},out _)!="Alice hugs Bob today demo")throw new Exception();
Console.WriteLine("Import, legacy settings, preview and variables passed");
var dir=Directory.CreateTempSubdirectory();
try{
 var picker=new SoundPicker();
 var rule=new Rule("!laugh",dir.FullName,random:true,aliases:"!lol, !haha");
 var path=Path.Combine(dir.FullName,"one.MP3");
 var sub=dir.CreateSubdirectory("sub");
 File.WriteAllText(Path.Combine(sub.FullName,"two.wav"),"");
 File.WriteAllText(Path.Combine(dir.FullName,"skip.txt"),"");
 try{picker.Pick(rule);throw new Exception("empty");}catch(IOException){}
 File.WriteAllText(path,"");
 if(picker.Pick(rule)!=path||picker.Pick(rule)!=path)throw new Exception("single");
 if(picker.Pick(rule with {recursive=true})==path)throw new Exception("nested");
 var last=picker.Pick(rule);
 File.WriteAllText(Path.Combine(dir.FullName,"new.wav"),"");
 for(int i=0;i<100;i++){var next=picker.Pick(rule);if(next==last)throw new Exception("repeat");last=next;}
 legacy.Save("",rule);
 if(legacy.Run("!LOL","a",0,x=>hits++,out _)!="Playing !laugh"||!legacy.Run("!haha","b",0,x=>hits++,out _).StartsWith("Cooldown"))throw new Exception("aliases");
 var old=legacy.items.Where(r=>r.file!="").ToArray();
 try{legacy.Manage(old,[rule with {cmd="!time"}],()=>{});throw new Exception("accepted duplicate");}catch(Exception e)when(e.Message.Contains("assigned")){}
 legacy.Manage(old,[rule with {volume=25}],()=>{});
 if(!File.Exists(path)||legacy.items.Count!=3||legacy.items.Last().volume!=25)throw new Exception("manage");
 if(legacy.items.First().aliases!="")throw new Exception("migration");
 Console.WriteLine("Shuffle, new files, nested, repeat, aliases, rollback and bulk removal passed");
}finally{dir.Delete(true);}
await Program.ValidateV4();
