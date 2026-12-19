using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;

namespace PiSense;

public sealed class Client : IDisposable
{
    readonly HttpClient http;
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PiSense");
    public string Host {get;}
    public Client(string address, string pin)
    {
        Host = address.Trim();
        if (Uri.CheckHostName(Host) is not (UriHostNameType.Dns or UriHostNameType.IPv4))
            throw new ArgumentException("Pi의 IP 주소 또는 호스트 이름을 입력하세요.");
        var handler = new HttpClientHandler { AllowAutoRedirect=false, UseProxy=false };
        handler.ServerCertificateCustomValidationCallback = (_,cert,_,_) => cert != null &&
            cert.GetCertHashString(HashAlgorithmName.SHA256)==pin && DateTime.Now>=cert.NotBefore && DateTime.Now<=cert.NotAfter;
        http = new HttpClient(handler) { BaseAddress=new Uri($"https://{Host}:8743/"), Timeout=TimeSpan.FromSeconds(12) };
    }

    public static async Task<Client> Connect(string address,string code, Window owner)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder,Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(address)))+".bin");
        string pin,token;
        if (code.Length>0)
        {
            pin="";
            using var handler = new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false};
            handler.ServerCertificateCustomValidationCallback=(_,cert,_,_)=>{
                pin = cert?.GetCertHashString(HashAlgorithmName.SHA256) ?? "";
                return false; // Probe only. No HTTP data is sent before confirmation.
            };
            using var probe = new HttpClient(handler){Timeout=TimeSpan.FromSeconds(5)};
            using var check = new Client(address,"");
            try { await probe.GetAsync(check.http.BaseAddress); } catch(HttpRequestException) when (pin.Length==64) { }
            if(pin.Length!=64 || MessageBox.Show(owner,
                "Pi 터미널의 SHA-256 지문이 아래와 정확히 일치하나요?\n\n"+
                string.Join(":",pin.Chunk(2).Select(a=>new string(a))),"Pi 인증서 확인",
                MessageBoxButton.YesNo, MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)
                throw new InvalidOperationException("인증서 확인을 취소했습니다.");
            using var enroll = new Client(address,pin);
            token = await enroll.Enroll(code);
            var secret = JsonSerializer.SerializeToUtf8Bytes(new[]{pin,token});
            File.WriteAllBytes(path,ProtectedData.Protect(secret,null,DataProtectionScope.CurrentUser));
        }
        else
        {
            if (!File.Exists(path)) throw new InvalidOperationException("처음 연결할 때는 Pi에서 sudo pi-sense enroll을 실행하고 등록 코드를 입력하세요.");
            var saved = JsonSerializer.Deserialize<string[]>(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser))!;
            pin=saved[0]; token=saved[1];
        }
        var client = new Client(address,pin);
        client.SetToken(token);
        return client;
    }

    void SetToken(string token) => http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",token);
    public async Task<string> Enroll(string code)
    {
        string token=(await Send("enroll",new {code}))["token"]!.GetValue<string>();
        SetToken(token);
        return token;
    }

    public async Task<JsonObject> Send(string path,object? data=null,CancellationToken cancellation=default)
    {
        using var body = data==null ? null : new StringContent(JsonSerializer.Serialize(data),System.Text.Encoding.UTF8,"application/json");
        using var reply = body==null ? await http.GetAsync(path,cancellation) : await http.PostAsync(path,body,cancellation);
        var obj = (await reply.Content.ReadFromJsonAsync<JsonObject>(cancellationToken:cancellation))!;
        if(!reply.IsSuccessStatusCode)
            throw new InvalidOperationException(obj["error"]?.ToString() ?? reply.StatusCode.ToString());
        return obj;
    }
    public void Dispose() => http.Dispose();
}
