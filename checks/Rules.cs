using System.Text.RegularExpressions;
record Rule(string cmd,string file="",string reply="",int volume=50,int delay=10,int personal=20,string role="Everyone",bool enabled=true);
class Rules {
 public List<Rule> items {get;set;} = new();
 public string folder {get;set;}="";
 public string channel {get;set;}="";
 public string client {get;set;}="";
 public bool mute {get;set;}
 readonly Dictionary<string,long> until=new();
 public void Save(string old,Rule r){
  if(!Regex.IsMatch(r.cmd,@"^![a-z0-9_-]{1,32}$")||r.delay<0||r.personal<0||r.volume is <0 or >100||r.delay>86400||r.personal>86400)throw new Exception("Check command and slider values.");
  if(items.Any(a=>a.cmd==r.cmd && a.cmd!=old))throw new Exception("Command already assigned.");
  if(r.file==""&&(string.IsNullOrWhiteSpace(r.reply)||r.reply.Length>180||r.reply.Contains('\n')||r.reply.Contains('\r')||r.reply.TrimStart().StartsWith("/")||r.reply.TrimStart().StartsWith(".")))throw new Exception("Enter a plain chat response up to 180 characters.");
  items.RemoveAll(x=>x.cmd==old);items.Add(r);
 }
 public void Batch(Rule[] rules,Action persist){
  var before=items;
  items=new(before);
  try{foreach(var r in rules)Save("",r);persist();}
  catch{items=before;throw;}
 }
 public string Run(string msg,string user,int rank,Action<Rule> play,out string reply){
  reply="";
  var r=items.Find(x=>x.enabled&&x.cmd==msg.Trim().Split(' ')[0].ToLowerInvariant());
  if(r==null)return "No active command";
  if(rank<Renderer.Rank(r.role))return "Permission denied";
  if(r.file!=""&&mute)return "Muted";
  var now=Environment.TickCount64;var key=r.cmd+" "+user;
  var wait=Math.Max(until.GetValueOrDefault(key),until.GetValueOrDefault(r.cmd))-now;
  if(wait>0)return $"Cooldown · {(wait+999)/1000}s left";
  if(r.file!="")play(r);else {
   var result=Renderer.Render(r.reply,user,msg.Trim()[r.cmd.Length..].Trim(),channel);
   if(result.warning!="")return result.warning;
   reply=result.text;
  }
  if(until.Count>500)foreach(var k in until.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray())until.Remove(k);
  until[key]=now+r.personal*1000;until[r.cmd]=now+r.delay*1000;
  return reply==""?"Playing "+r.cmd:reply;
 }
}
