using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
record Reward(string id,string title,string file,bool random,bool recursive,int volume,bool enabled,bool video);
partial class Program{
 static CancellationTokenSource rewardSession=new(),videoSession=new();
 static string rewardStatus="Disabled",obsStatus="Not connected";
 static Queue<Reward> videos=new();
 static bool videoPlaying;
 static Task videoTask=Task.CompletedTask;
 static string obsSecret=>Path.Combine(home,"obs.dat");
 static void RestartRewards(){
  rewardSession.Cancel();rewardSession=new();
  rewardStatus=db.rewards.Any(x=>x.enabled)?"Waiting for broadcaster":"Disabled";
  if(owner!=""&&broadcast!=""&&db.rewards.Any(x=>x.enabled))_=RewardLoop(owner,rewardSession.Token);
 }
 static async Task RewardLoop(string token,CancellationToken ct){
  while(!ct.IsCancellationRequested){
   try{
    await EventSocket(token,[("channel.channel_points_custom_reward_redemption.add",new(){{"broadcaster_user_id",broadcast}})],(type,e)=>{
     var id=Str(e.GetProperty("reward"),"id");
     var r=db.rewards.Find(x=>x.id==id&&x.enabled);
     if(r!=null)PlayReward(r);
     return Task.CompletedTask;
    },()=>rewardStatus="Listening",ct);
   }catch(Exception){if(ct.IsCancellationRequested)return;rewardStatus="Reconnecting · check broadcaster authorization";}
   try{await Task.Delay(10000,ct);}catch{return;}
  }
 }
 static async Task<object> RewardList(){
  if(owner==""||broadcast=="")throw new Exception("Link broadcaster first.");
  return (await ApiCall("channel_points/custom_rewards?broadcaster_id="+broadcast,token:owner)).EnumerateArray().Select(x=>new{id=Str(x,"id"),title=Str(x,"title")}).ToArray();
 }
 static void PlayReward(Reward r){
  if(db.mute){activity="Muted reward";return;}
  if(!r.video){Submit(new(new("reward-"+r.id,r.file,volume:r.volume,random:r.random,recursive:r.recursive),false));return;}
  if(db.obsSource==""){activity="Configure OBS media source first";return;}
  if(videoPlaying){
   if(db.settings.mode=="Interrupt"){StopVideo();}
   else if(db.settings.mode=="Queue"&&videos.Count<db.settings.limit){videos.Enqueue(r);return;}
   else{activity="Video reward skipped while busy";return;}
  }
  videoPlaying=true;videoTask=PlayAfter(videoTask,r,videoSession.Token);
 }
 static async Task PlayAfter(Task prior,Reward r,CancellationToken ct){try{await prior;}catch{}if(!ct.IsCancellationRequested)await PlayVideo(r,ct);}
 static void SkipVideo(){videoSession.Cancel();videoSession=new();videoPlaying=false;if(videos.TryDequeue(out var next))PlayReward(next);}
 static void StopVideo(){videoSession.Cancel();videoSession=new();videos.Clear();videoPlaying=false;}
 static async Task PlayVideo(Reward r,CancellationToken ct){
  try{
   string path=r.file;
   if(r.random){
    var files=await Task.Run(()=>Directory.EnumerateFiles(r.file,"*",new EnumerationOptions{RecurseSubdirectories=r.recursive,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System}).Where(x=>VideoFile(x)).ToArray(),ct);
    if(files.Length==0)throw new Exception("No video clips found");path=files[Random.Shared.Next(files.Length)];
   }
   if(!File.Exists(path))throw new Exception("Video missing");
   using var ws=await ConnectObs(ct);
   var source=db.obsSource;
   await ObsRequest(ws,"SetInputSettings",new{inputName=source,inputSettings=new{is_local_file=true,local_file=path,looping=false},overlay=true},ct);
   await ObsRequest(ws,"SetInputVolume",new{inputName=source,inputVolumeMul=r.volume/100d},ct);
   await ObsRequest(ws,"TriggerMediaInputAction",new{inputName=source,mediaAction="OBS_WEBSOCKET_MEDIA_INPUT_ACTION_RESTART"},ct);
   activity="Playing reward · "+Path.GetFileName(path);
   try{
    await Task.Delay(750,ct);
    var end=DateTime.UtcNow.AddHours(2);
    while(DateTime.UtcNow<end){
     var result=await ObsRequest(ws,"GetMediaInputStatus",new{inputName=source},ct);
     if(Str(result,"mediaState") is "OBS_MEDIA_STATE_ENDED" or "OBS_MEDIA_STATE_STOPPED" or "OBS_MEDIA_STATE_ERROR" or "OBS_MEDIA_STATE_NONE")break;
     await Task.Delay(700,ct);
    }
   }finally{
    if(ct.IsCancellationRequested)try{using var cleanup=new CancellationTokenSource(3000);using var stopWs=await ConnectObs(cleanup.Token);await ObsRequest(stopWs,"TriggerMediaInputAction",new{inputName=source,mediaAction="OBS_WEBSOCKET_MEDIA_INPUT_ACTION_STOP"},cleanup.Token);}catch{}
   }
  }catch(Exception e){if(!ct.IsCancellationRequested)activity="OBS · "+e.Message;}
  finally{
   if(!ct.IsCancellationRequested){videoPlaying=false;if(videos.TryDequeue(out var next)){await Task.Yield();PlayReward(next);}}
  }
 }
 static bool VideoFile(string p)=>Path.GetExtension(p).ToLowerInvariant() is ".mp4" or ".mkv" or ".webm" or ".mov" or ".avi";
 static async Task<ClientWebSocket> ConnectObs(CancellationToken ct){
  var ws=new ClientWebSocket();
  try{
   using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(5000);
   await ws.ConnectAsync(new Uri("ws://127.0.0.1:"+db.obsPort),timeout.Token);
   var hello=(await ReadSocket(ws,5,timeout.Token)).GetProperty("d");
   if(!hello.TryGetProperty("authentication",out var auth))throw new Exception("Enable password authentication in OBS.");
   string password=File.Exists(obsSecret)?Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(obsSecret),null,DataProtectionScope.CurrentUser)):"";
   string Hash(string s)=>Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
   var authentication=Hash(Hash(password+Str(auth,"salt"))+Str(auth,"challenge"));
   await SocketSend(ws,new{op=1,d=new{rpcVersion=1,authentication,eventSubscriptions=0}},timeout.Token);
   if((await ReadSocket(ws,5,timeout.Token)).GetProperty("op").GetInt32()!=2)throw new Exception("OBS identification failed");
   obsStatus="Connected";return ws;
  }catch{ws.Dispose();obsStatus="Connection failed";throw;}
 }
 static async Task SocketSend(ClientWebSocket ws,object data,CancellationToken ct)=>await ws.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(data)),WebSocketMessageType.Text,true,ct);
 static async Task<JsonElement> ObsRequest(ClientWebSocket ws,string type,object args,CancellationToken ct){
  string id=Guid.NewGuid().ToString("N");
  await SocketSend(ws,new{op=6,d=new{requestType=type,requestId=id,requestData=args}},ct);
  while(true){
   var packet=await ReadSocket(ws,5,ct);
   if(packet.GetProperty("op").GetInt32()!=7)continue;
   var d=packet.GetProperty("d");if(Str(d,"requestId")!=id)continue;
   if(!d.GetProperty("requestStatus").GetProperty("result").GetBoolean())throw new Exception("OBS rejected "+type+" · check source");
   return d.TryGetProperty("responseData",out var data)?data:default;
  }
 }
}
