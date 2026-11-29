using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("KernelChecks")]

namespace Liandan.Ceo
{
    // Only numeric transport metadata and game identifiers leave the adapter.
    public sealed class CeoRequestStats
    {
        readonly List<JsonObject> requests=new List<JsonObject>();
        internal JsonObject Begin(string ceo,int month,string operation,int inputBytes)
        {
            var row=new JsonObject {["ceo"]=ceo,["month"]=month,["operation"]=operation,
                ["status"]="pending",["estimatedTokens"]=(inputBytes+3)/4};
            lock(requests) requests.Add(row);
            return row;
        }
        internal void End(JsonObject row,long ms,string status,int outputBytes,long? usage)
        {
            lock(requests)
            {
                row["ms"]=ms; row["status"]=status;
                row["estimatedTokens"]=(int)row["estimatedTokens"]!+(outputBytes+3)/4;
                row["usageTokens"]=usage;
            }
        }
        public JsonObject Summary()
        {
            lock(requests) return new JsonObject {
                ["requestCount"]=requests.Count, ["requests"]=new JsonArray(requests.Select(r=>r.DeepClone()).ToArray()),
                ["usageTokens"]=requests.Sum(r=>(long?)r["usageTokens"]??0),
                ["usageRequests"]=requests.Count(r=>r["usageTokens"]!=null),
                ["totalTokens"]=requests.Sum(r=>(long?)r["usageTokens"]??(int)r["estimatedTokens"]!)};
        }
    }

    public static class LocalKey
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Blob { public int Length; public IntPtr Data; }
        [DllImport("crypt32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
        static extern bool CryptProtectData(ref Blob input,string description,IntPtr entropy,IntPtr reserved,IntPtr prompt,int flags,out Blob output);
        [DllImport("crypt32.dll",SetLastError=true)]
        static extern bool CryptUnprotectData(ref Blob input,IntPtr description,IntPtr entropy,IntPtr reserved,IntPtr prompt,int flags,out Blob output);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr value);
        static byte[] Transform(byte[] bytes,bool protect)
        {
            var pin=GCHandle.Alloc(bytes,GCHandleType.Pinned);
            var input=new Blob { Length=bytes.Length,Data=pin.AddrOfPinnedObject() };
            var output=new Blob();
            try
            {
                // CRYPTPROTECT_UI_FORBIDDEN; no LOCAL_MACHINE flag.
                bool ok=protect?CryptProtectData(ref input,"Liandan",IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,1,out output):
                    CryptUnprotectData(ref input,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,1,out output);
                if (!ok)
                {
                    int code=Marshal.GetLastWin32Error();
                    throw new System.ComponentModel.Win32Exception(code,"DPAPI CurrentUser (0x"+code.ToString("X8")+")");
                }
                var result=new byte[output.Length]; Marshal.Copy(output.Data,result,0,result.Length); return result;
            }
            finally
            {
                if (output.Data!=IntPtr.Zero)
                {
                    for(int i=0;i<output.Length;i++) Marshal.WriteByte(output.Data,i,0);
                    LocalFree(output.Data);
                }
                pin.Free(); Array.Clear(bytes,0,bytes.Length);
            }
        }
        public static string Protect(string value) => Convert.ToBase64String(Transform(Encoding.UTF8.GetBytes(value),true));
        public static string Reveal(string encrypted)
        {
            var bytes=Transform(Convert.FromBase64String(encrypted),false);
            try {return Encoding.UTF8.GetString(bytes);} finally {Array.Clear(bytes,0,bytes.Length);}
        }
    }

    public sealed class RemoteCeoProvider : ICeoProvider
    {
        static readonly HttpClient transport=new HttpClient(Handler()) {Timeout=Timeout.InfiniteTimeSpan};
        // Unity 的 Mono 不一定读 Windows 的系统代理；按 环境变量 → 注册表(IE/系统代理) 的顺序显式设置，没有就直连。
        static HttpClientHandler Handler()
        {
            var handler=new HttpClientHandler { AllowAutoRedirect=false,UseCookies=false };
            var proxy=SystemProxy();
            if (proxy!=null) { handler.Proxy=proxy; handler.UseProxy=true; }
            return handler;
        }
        // Unity 的 Mono 不一定自动用 Windows 系统代理（如 Clash 的 127.0.0.1:7897）：先看环境变量，再读系统代理设置，都没有就直连。
        internal static System.Net.IWebProxy? SystemProxy()
        {
            foreach (var name in new[]{"HTTPS_PROXY","https_proxy","ALL_PROXY","all_proxy","HTTP_PROXY","http_proxy"})
                if (Uri.TryCreate(Environment.GetEnvironmentVariable(name),UriKind.Absolute,out var fromEnv)) return new System.Net.WebProxy(fromEnv,true);
            try { return System.Net.WebRequest.GetSystemWebProxy(); } catch { return null; }
        }
        readonly HttpClient client;
        readonly Func<string,string> decrypt;
        readonly bool anthropic;
        readonly Uri uri;
        readonly string model,encrypted;
        readonly CeoRequestStats? stats;
        readonly string ceo;
        readonly int month;
        static int sends;
        public static int NetworkRequests => Volatile.Read(ref sends);
        public bool CanReadLocalKey()
        {
            try { return !string.IsNullOrWhiteSpace(decrypt(encrypted)); }
            catch { return false; }
        }
        public RemoteCeoProvider(string type,string address,string model,string encrypted)
            : this(type,address,model,encrypted,transport,LocalKey.Reveal) { }
        public RemoteCeoProvider(string type,string address,string model,string encrypted,CeoRequestStats? stats,string ceo,int month)
            : this(type,address,model,encrypted,transport,LocalKey.Reveal,stats,ceo,month) { }
        internal RemoteCeoProvider(string type,string address,string model,string encrypted,HttpClient client,Func<string,string> decrypt,
            CeoRequestStats? stats=null,string ceo="",int month=0)
        {
            this.client=client; this.decrypt=decrypt;
            this.stats=stats; this.ceo=ceo; this.month=month;
            if (type!="openai" && type!="anthropic" || string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(encrypted) ||
                !Uri.TryCreate(address,UriKind.Absolute,out var root) || !(root.Scheme=="https" || root.Scheme=="http" && root.IsLoopback) ||
                root.UserInfo.Length!=0 || root.Query.Length!=0 || root.Fragment.Length!=0) throw new ArgumentException("config");
            anthropic=type=="anthropic"; this.model=model; this.encrypted=encrypted;
            uri=new Uri(root.AbsoluteUri.TrimEnd('/')+(anthropic?"/messages":"/chat/completions"));
        }
        public async Task<string> Send(string operation,JsonObject context,CancellationToken token)
        {
            string instruction="You are in a fictional business simulation. Use only the supplied fictional names. Output one JSON object, without markdown. "+CeoProtocol.Instructions[operation];
            var messages=new JsonArray();
            var body=new JsonObject {["model"]=model,["messages"]=messages};
            using var request=new HttpRequestMessage(HttpMethod.Post,uri);
            string secret=decrypt(encrypted);
            if (anthropic)
            {
                body["system"]=instruction; body["max_tokens"]=2048;
                request.Headers.Add("x-api-key",secret); request.Headers.Add("anthropic-version","2023-06-01");
            }
            else
            {
                request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",secret);
                body["response_format"]=new JsonObject {["type"]="json_object"};
                messages.Add(new JsonObject {["role"]="system",["content"]=instruction});
            }
            messages.Add(new JsonObject {["role"]="user",["content"]=context.ToJsonString()});
            string payload=body.ToJsonString();
            request.Content=new StringContent(payload,Encoding.UTF8,"application/json");
            var row=stats?.Begin(ceo,month,operation,Encoding.UTF8.GetByteCount(payload));
            var watch=row==null?null:Stopwatch.StartNew();
            string status="error"; long? usage=null; int outputBytes=0;
            try
            {
                Interlocked.Increment(ref sends);
                using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) throw new ProviderFailure("HTTP "+(int)response.StatusCode);
                using var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                using var bytes=new MemoryStream();
                var buffer=new byte[4096];
                int size;
                while ((size=await stream.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false))>0)
                {
                    if (bytes.Length+size>131072) throw new ProviderFailure("JSON");
                    bytes.Write(buffer,0,size);
                }
                var envelope=JsonNode.Parse(Encoding.UTF8.GetString(bytes.ToArray()))!;
                if (row!=null && envelope["usage"] is JsonObject counts)
                {
                    long? Tokens(string key) => counts[key] is JsonValue v && v.TryGetValue<long>(out var n) && n>=0 && n<=int.MaxValue ? n:null;
                    usage=Tokens("total_tokens") ?? (Tokens("prompt_tokens")+Tokens("completion_tokens"))
                        ?? (Tokens("input_tokens")+Tokens("output_tokens"));
                }
                string? result=anthropic?string.Concat(envelope["content"]!.AsArray().Where(n=>n?["type"]?.ToString()=="text").Select(n=>n!["text"]?.GetValue<string>())):
                    envelope["choices"]?[0]?["message"]?["content"]?.GetValue<string>();
                if (result==null || result.IndexOf(secret,StringComparison.Ordinal)>=0) throw new ProviderFailure("JSON");
                status="ok"; outputBytes=Encoding.UTF8.GetByteCount(result);
                return result;
            }
            catch(OperationCanceledException) {status="cancelled"; throw;}
            catch(ProviderFailure failure) {status=failure.Message; throw;}
            finally {if(row!=null) stats!.End(row,watch!.ElapsedMilliseconds,status,outputBytes,usage);}
        }
        public sealed class ProviderFailure : Exception { internal ProviderFailure(string category):base(category){} }
    }

    public sealed class MockCeoProvider : ICeoProvider
    {
        readonly string mode;
        public int Calls {get;private set;}
        public MockCeoProvider(string mode="legal") {this.mode=mode;}
        public async Task<string> Send(string operation,JsonObject context,CancellationToken token)
        {
            Calls++;
            if (mode=="timeout") await Task.Delay(Timeout.Infinite,token);
            if (mode=="garbled") return "???";
            if (operation=="test") return "{\"ok\":true}";
            if (operation=="decision") return new JsonObject {["action"]=mode=="invalid"?"drainCash":context["menu"]?[0]?["id"]?.DeepClone()}.ToJsonString();
            if(operation=="talk" && context["message"]?.ToString() is string message)
            {
                if(message.Contains("拒绝")) return new JsonObject {["reply"]="这次条件谈不拢，我们先各做各的。",["offer"]=null}.ToJsonString();
                if(message.Contains("闲聊")) return new JsonObject {["reply"]="新品发布前我也睡不好。下月再聊。",["offer"]=null}.ToJsonString();
            }
            if (operation=="talk") return new JsonObject {["reply"]="我们可以一起做场发布会。",["offer"]=new JsonObject {
                ["kind"]="pr",["value"]=mode=="invalid"?999:2,["months"]=1,["quantity"]=1}}.ToJsonString();
            var items=new JsonArray();
            if (mode=="unsupportedBreach")
                foreach (var talk in context["pending"]!.AsArray())
                    items.Add(new JsonObject {["agreement"]=talk!["id"]!.DeepClone(),["status"]="breach",["reason"]="实际行动未记录联合发布会。"});
            var owner=context["ceos"]!.AsObject().First(p=>(bool)p.Value!["connected"]!).Key;
            return new JsonObject {["id"]=context["id"]!.DeepClone(),["items"]=items,["summary"]="本月会议结束。",
                ["memory"]=new JsonArray(new JsonObject {["ceo"]=owner,["target"]="player",["rel"]=1,["trust"]=1,["tag"]="event",["text"]="记下了本月会谈。"})}.ToJsonString();
        }
    }
}
