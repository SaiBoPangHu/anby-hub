using System.Text.Json;
using PhoneBox.Agent;

// In-process tests with no live credentials, network traffic or phone commands.
static void Check(bool value, string detail)
{
    if (!value) throw new InvalidOperationException(detail);
}
var context = new DefaultHttpContext();
var store = new ConfigStore();
var usb = new UsbLink();
context.RequestServices = store;
context.Connection.LocalPort = usb.Port;
context.Request.Scheme = "https";
bool Allowed() => AiLink.Allowed(context, usb);
Check(Allowed(), "trusted USB");
RequestGate.Authenticated = false;
Check(!Allowed(), "browser");
RequestGate.Authenticated = true;
context.Connection.LocalPort++;
Check(!Allowed(), "LAN or admin");
context.Connection.LocalPort--;
context.Request.Scheme = "http";
Check(!Allowed(), "HTTP");
context.Request.Scheme = "https";
usb.Identities = ["other"];
Check(!Allowed(), "second phone");
usb.Identities = ["test", "other"];
Check(!Allowed(), "ambiguous");
usb.Identities = ["test"];
store.Get().TrustedUsbSerials = [];
Check(!Allowed(), "revoked");
store.Get().TrustedUsbSerials = ["test"];
store.Get().Enabled = false;
Check(!Allowed(), "ignored");
store.Get().Enabled = true;
Hub.Pref.AiUsbSerial = null;
Check(!Allowed(), "not provisioned");
Hub.Pref.AiUsbSerial = "test";
Check(Allowed(), "reconnect");
bool Read(string query, string page="a35-control", bool? screen=false)
{
    context.Request.QueryString = new QueryString(query);
    return AiLink.TryRead(context.Request.Query, page, screen, out _, out _, out _);
}
Check(Read("?page=a35-home","a35-home",null), "legacy");
Check(Read("?ai=tasks") && Read("?ai=quota&aiSince=45"), "supported views");
Check(!Read("?ai=tasks","a35-game") && !Read("?ai=tasks","a35-control",true), "other page or clock");
foreach (var q in new[] {"?ai=post","?ai=quota&ai=tasks","?aiSince=1","?ai=tasks&aiSince=0",
    "?ai=quota&aiSince=1&aiSince=1","?ai=quota&aiSince=9007199254740992","?ai=quota&aiSince=-1"})
    Check(!Read(q),q);
string Body(bool allow,string? view,long rev=0) =>
    JsonSerializer.Serialize(AiLink.Response(allow,view,rev),JsonSerializerOptions.Web);
Check(!Body(false,"tasks").Contains("services") && !Body(true,null).Contains("services"),"opt-in only");
var full=Body(true,"tasks");
Check(!full.Contains("private") && !full.Contains("history") && full.Contains("percent") && full.Contains("codex"),"explicit safe projection");
Check(Body(true,"quota",45).Contains("\"ai\":null") && AiLink.Unchanged==1 && AiLink.Sent==1,"delta");
var cadence = new AnbyAccess.CardCadence();
cadence.Report("test","a35-control","workbench",1000);
Check(cadence.SampleMs(1100)==2000,"reduce unnecessary desktop sampling");
cadence.Report("other","a35-game",null,1300);
Check(cadence.SampleMs(1400)==1000,"separate game subscriber");
AiLink.View("tasks");
AiLink.View("tasks");
AiLink.View("quota");
AiLink.View(null);
Check(AnbyHub.Workbench.Views.SequenceEqual(["tasks","quota","off"]),"subscription transitions");
string SceneOf(string q, string page="a35-home", bool clock=false)
{
    context.Request.QueryString = new QueryString(q);
    return AiLink.TryRead(context.Request.Query, page, clock, out _, out _, out var scene) ? scene : "invalid";
}
Check(SceneOf("?page=a35-home")=="offline" && SceneOf("?alertView=active")=="home", "client capability");
Check(SceneOf("?alertView=quiet")=="quiet" && SceneOf("?alertView=active","a35-home",true)=="quiet","clock and overlays");
Check(SceneOf("?alertView=active","a35-game")=="game" && SceneOf("?alertView=active&ai=quota","a35-control")=="workbench","restricted pages");
Check(SceneOf("?alertView=on")=="invalid" && SceneOf("?alertView=quiet&alertView=active")=="invalid"
    && SceneOf("?alertView=off&ai=tasks","a35-control")=="invalid","invalid and idle alert views");
string Reply(string scene, bool allow=true) =>
    JsonSerializer.Serialize(AiLink.Response(allow,null,0,scene),JsonSerializerOptions.Web);
long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
void Next(long seq) => AnbyHub.Workbench.Reminders = new(2,new(seq,"codex","low","codex","5h",20));
Next(now-20000);
AiLink.View(null,"home");
Check(Reply("home").Contains("\"aiNotice\":null"), "no backlog on initial connect");
Next(now-18000);
Check(Reply("home").Contains("\"aiNotice\":null"), "stale skipped");
Next(now);
Check(!Reply("home",false).Contains("aiWaiting") && !Reply("home",false).Contains("codex"),"no USB permission");
var notice = Reply("home");
Check(notice.Contains("\"aiWaiting\":2") && notice.Contains("\"threshold\":20") && !notice.Contains("private"),"anonymous alert");
Check(!Reply("home").Contains("threshold") && AiLink.AlertsSent==1,"no duplicate delivery");
AnbyHub.Workbench.GameActive = ()=>true;
Next(++now);
Check(!Reply("home").Contains("threshold"),"desktop game wins over phone page");
AnbyHub.Workbench.GameActive = null;
foreach(var quiet in new[] {"game","control","workbench","quiet","offline"})
{
    AiLink.View(null,quiet);
    Next(++now);
    Check(!Reply(quiet).Contains("threshold"),quiet);
    AiLink.View(null,"home");
    Check(!Reply("home").Contains("threshold"),"silent transition");
}
Hub.Reminders=new(false,false,false,true);
Next(++now);
Check(Reply("home").Contains("\"aiWaiting\":0") && !Reply("home").Contains("threshold"),"options");
AiLink.View("tasks","workbench");
await Task.Delay(16000);
Check(AiLink.Mode==null && AiLink.Scene=="offline" && AnbyHub.Workbench.Views.Last()=="off","dead connection expiry");
Console.WriteLine("PASS alert scope, defaults, stale, game, quiet, reconnect, privacy, and deduplication.");
Console.WriteLine("PASS USB, opt-in, compatibility, missing/duplicate fields, privacy, delta, cadence, release and timeout.");

namespace PhoneBox.Agent
{
    sealed class Hub
    {
        public static Hub Pref = new();
        public static AnbyHub.ReminderOptions Reminders = new();
        public string? AiUsbSerial="test";
        public static void Post(Action a)=>a();
    }
    sealed class AgentConfig
    {
        public bool Enabled=true;
        public bool UsesUsbDevice(string _) => Enabled;
        public List<string>? TrustedUsbSerials=["test"];
        public static bool IsNetworkSerial(string val)=>val.Contains(':');
    }
    sealed class ConfigStore : IServiceProvider
    {
        readonly AgentConfig config = new();
        public AgentConfig Get()=>config;
        public object? GetService(Type t) => t == typeof(ConfigStore) ? this : null;
    }
    sealed class UsbLink
    {
        public int Port=3456;
        public string[] Identities=["test"];
        public string[] SerialsOf(string? _)=>Identities;
    }
    static class RequestGate
    {
        public static bool Authenticated=true;
        public static bool FromPhone(HttpContext _) => Authenticated;
    }
}
namespace AnbyHub
{
    record ReminderOptions(bool Waiting=true,bool Completion=false,bool LowQuota=true,bool PhoneFirst=true);
    record ReminderNotice(long Seq,string Id,string Kind,string Group,string Period,int Threshold,string Extra="private");
    record ReminderFeed(int Waiting,ReminderNotice? Notice);
    static class Workbench
    {
        public static Func<bool>? GameActive;
        public static ReminderFeed Reminders = new(0,null);
        public static void PhoneScene(string _) { }
        public static readonly List<string> Views=[];
        public static void Phone(bool active,bool details) => Views.Add(!active?"off":details?"quota":"tasks");
        public record Limit(string Group,string Period,double Percent,double? Amount,long Reset,string Extra="private");
        public record Service(string Id,string State,int Active,int Waiting,long Since,long Captured,string QuotaState,Limit[] Limits,string Extra="private");
        public record Board(long Revision,long CheckedAt,Service[] Services,string History="private");
        public static readonly Board Snapshot = new(45,100,[new("codex","running",1,0,50,90,"ok",[new("codex","5h",42,null,600)])]);
    }
}
