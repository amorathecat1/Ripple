using System.IO;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
partial class Program{
 static CancellationTokenSource session=new();
 static HttpClient http=new(){BaseAddress=new Uri("https://id.twitch.tv/oauth2/"),Timeout=TimeSpan.FromSeconds(20)};
 sealed class Scope(Action end):IDisposable{public void Dispose()=>end();}
 static IDisposable CancelOnDispose(CancellationTokenSource source,CancellationToken parent)=>new Scope(()=>{source.Cancel();if(!parent.IsCancellationRequested&&accessChat!=""){events="Reconnecting";accessChat="";live="";}});
 static void Disconnect(){session.Cancel();File.Delete(ownerFile);manager.Cancel();owner="";ownerState="Not linked";ownerCode="";accessChat=broadcast=live=broadcastName=category="";events="Waiting for Twitch";code="";status="Offline";File.Delete(auth);}
 static void Start(bool fresh){session.Cancel();session=new();if(File.Exists(ownerFile))Link(false);_=Connect(fresh,session.Token);}
 static async Task Connect(bool fresh,CancellationToken ct,bool admin=false){
  string auth=admin?ownerFile:Program.auth;
  string scopes=admin?"channel:manage:broadcast":"chat:read chat:edit";
  async Task<JsonElement> Post(string path,Dictionary<string,string> form){
   form["client_id"]=db.client;
   using var result=await http.PostAsync(path,new FormUrlEncodedContent(form),ct);
   var data=JsonSerializer.Deserialize<JsonElement>(await result.Content.ReadAsStringAsync(ct));
   ct.ThrowIfCancellationRequested();return data;
  }
  void Store(JsonElement token){
   if(!token.TryGetProperty("access_token",out _))throw new Exception();
   File.WriteAllBytes(auth+".tmp",ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(token),null,DataProtectionScope.CurrentUser));File.Move(auth+".tmp",auth,true);
  }
  try{
   if(!admin)status="Connecting";
   if(fresh){
    var dev=await Post("device",new(){{"scopes",scopes}});
    if(admin){ownerCode=Str(dev,"user_code");ownerState="Awaiting approval";}else{code=Str(dev,"user_code");status="Awaiting approval";}
    var end=DateTime.UtcNow.AddSeconds(dev.GetProperty("expires_in").GetInt32());
    while(true){
     await Task.Delay(1000*Math.Max(5,dev.GetProperty("interval").GetInt32()),ct);
     if(DateTime.UtcNow>end)throw new Exception();
     var token=await Post("token",new(){{"device_code",dev.GetProperty("device_code").GetString()!},{"scopes",scopes},{"grant_type","urn:ietf:params:oauth:grant-type:device_code"}});
     if(token.TryGetProperty("message",out var m)&&m.GetString()=="authorization_pending")continue;
     Store(token);if(admin)ownerCode="";else code="";break;
    }
   }
   while(!ct.IsCancellationRequested){
    try{
     if(!admin)status="Connecting";
     var token=JsonSerializer.Deserialize<JsonElement>(ProtectedData.Unprotect(File.ReadAllBytes(auth),null,DataProtectionScope.CurrentUser));
     string access=token.GetProperty("access_token").GetString()!;
     async Task<JsonElement> Validate(){
      using var req=new HttpRequestMessage(HttpMethod.Get,"validate");
      req.Headers.Authorization=new("OAuth",access);
      using var res=await http.SendAsync(req,ct);
      if((int)res.StatusCode==401)return default;
      res.EnsureSuccessStatusCode();
      return JsonSerializer.Deserialize<JsonElement>(await res.Content.ReadAsStringAsync(ct));
     }
     var v=await Validate();
     if(v.ValueKind==JsonValueKind.Undefined||v.GetProperty("expires_in").GetInt32()<120){
      Store(await Post("token",new(){{"grant_type","refresh_token"},{"refresh_token",token.GetProperty("refresh_token").GetString()!}}));continue;
     }
     var nick=v.GetProperty("login").GetString()!;
     ct.ThrowIfCancellationRequested();
     if(admin){
      if(nick!=db.channel){ownerState="Wrong account. Sign in as "+db.channel;File.Delete(auth);return;}
      owner=access;ownerState="Linked as "+nick;
      await Task.Delay(TimeSpan.FromSeconds(Math.Min(3000,v.GetProperty("expires_in").GetInt32()-100)),ct);
      continue;
     }
     using var connection=CancellationTokenSource.CreateLinkedTokenSource(ct);
     using var cleanup=CancelOnDispose(connection,ct);
     var life=connection.Token;
     _=Watch(access,life);
     const string host="irc.chat.twitch.tv";
     using var tcp=new TcpClient();await tcp.ConnectAsync(host,6697,ct);
     using var ssl=new SslStream(tcp.GetStream());await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=host},ct);
     using var reader=new StreamReader(ssl);
     using var writer=new StreamWriter(ssl,new UTF8Encoding(false)){AutoFlush=true,NewLine="\r\n"};
     await writer.WriteLineAsync($"PASS oauth:{access}\r\nNICK {nick}\r\nCAP REQ :twitch.tv/tags twitch.tv/commands twitch.tv/membership\r\nJOIN #{db.channel}");
     var sendLock=new SemaphoreSlim(1);
     long next=0;
     var recent=new Queue<(string text,long until)>();
     async Task Send(string text,bool pong=false){
      if(string.IsNullOrWhiteSpace(text)||text.Any(char.IsControl))return;
      await sendLock.WaitAsync(life);
      try{
       if(!pong){
        if(Encoding.UTF8.GetByteCount(text)>450)text=string.Concat(text.EnumerateRunes().Take(105).Select(x=>x.ToString()))+"…";
        await Task.Delay((int)Math.Max(0,next-Environment.TickCount64),life);
        next=Environment.TickCount64+1600;
        recent.Enqueue((text,Environment.TickCount64+15000));while(recent.Count>20)recent.Dequeue();
       }
       await writer.WriteLineAsync(pong?text:$"PRIVMSG #{db.channel} :{text}");
      }finally{sendLock.Release();}
     }
     async Task Respond(Task<string> pending){
      try{
       string result;
       try{result=await pending;}catch(Exception e){
        if(life.IsCancellationRequested)return;
        activity=e.Message;
        result=e.Message.StartsWith("Use an exact category")||e.Message.StartsWith("No matching Twitch")||e.Message.StartsWith("Use a title")?e.Message:"Ripple could not complete the request. Check the dashboard.";
       }
       if(!life.IsCancellationRequested)await Send(result);
      }catch{}
     }
     var check=DateTime.UtcNow.AddMinutes(50);
     var expiry=DateTime.UtcNow.AddSeconds(v.GetProperty("expires_in").GetInt32()-90);
     while(!ct.IsCancellationRequested){
      using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromMinutes(7));
      var line=await reader.ReadLineAsync(timeout.Token);if(line==null||line.StartsWith(":tmi.twitch.tv RECONNECT"))break;
      if(line.StartsWith("PING "))await Send("PONG "+line[5..],true);
      if(DateTime.UtcNow>=expiry)break;
      if(DateTime.UtcNow>=check){if((await Validate()).ValueKind==JsonValueKind.Undefined)break;check=DateTime.UtcNow.AddMinutes(50);}
      if(line.StartsWith($":{nick}!")&&line.Contains(" JOIN #")||line.Contains(" ROOMSTATE #")&&!line.Contains(" PRIVMSG "))status="Connected as "+nick;
      if(line.StartsWith(":tmi.twitch.tv NOTICE ")&&line.Contains("Login authentication failed"))throw new Exception();
      var parts=line.Split(' ',5);if(parts.Length!=5||parts[2]!="PRIVMSG"||parts[3]!="#"+db.channel||!parts[4].StartsWith(":"))continue;
      var user=parts[1].Split('!')[0].TrimStart(':');
      var tags=parts[0].TrimStart('@').Split(';');
      int rank=user==db.channel?3:tags.Contains("mod=1")?2:tags.Contains("subscriber=1")?1:0;
      try{
       var msg=parts[4][1..].Trim();
       if(user==nick&&recent.Any(e=>e.text==msg&&e.until>Environment.TickCount64))continue;
       bool command=msg.StartsWith('!');
       var intro=db.intros.Find(i=>i.enabled&&i.login==user);
       if(intro!=null&&user!=nick&&(!command||!db.settings.skipCommands)&&broadcast!=""&&
        (events!="EventSub connected"||live!=""&&(history.stream!=live||!history.seen.Contains(user))))_=Respond(Welcome(intro,life));
       if(!command)continue;
       var split=msg.Split(' ',2);
       var verb=split[0].ToLowerInvariant();
       if(verb is "!title" or "!game"){
        _=Respond(ChatControl(verb,split.Length>1?split[1].Trim():"",rank));continue;
       }
       var note=db.Run(parts[4][1..],user,rank,Trigger,out var reply);
       if(note!="No active command")activity=user+" · "+note;
       if(reply!=""&&Environment.TickCount64>=next)_=Respond(Task.FromResult(reply));
      }catch(FileNotFoundException){activity="Missing sound";}catch(Exception)when(!ct.IsCancellationRequested){activity="Check playback or chat connection";}
     }
    }catch(Exception e)when(e is IOException or SocketException or HttpRequestException or OperationCanceledException){}
    ct.ThrowIfCancellationRequested();status="Reconnecting";await Task.Delay(10000,ct);
   }
  }catch{if(!ct.IsCancellationRequested){if(admin){owner="";ownerCode="";ownerState="Link failed · retry";return;}code="";status="Connection failed · check Client ID and retry";}}
 }
}
