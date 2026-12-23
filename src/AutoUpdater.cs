using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
namespace ACTU {
 public class UpdateCheckResult {
    public DateTime RetryAfterUtc;
    public bool HasUpdate;
    public string LatestVersion=Theme.AppVersion,DownloadUrl="",ReleaseNotes="",StatusMessage="",Digest="";
    public long Size;
 }
 public static class AutoUpdater {
    public const string Repository="the-decrypter/LMT-Local-Model-Trainer-";
    public static string GetConfiguredRepo(){return Repository;}
    static HttpWebRequest Request(string url){
        var request=(HttpWebRequest)WebRequest.Create(url);
        request.UserAgent="LMT/"+Theme.AppVersion;
        request.Timeout=20000;request.ReadWriteTimeout=30000;
        return request;
    }
    public static UpdateCheckResult Parse(string json){return Parse(json,Repository);}
    static UpdateCheckResult Parse(string json,string repo){
        var r=new UpdateCheckResult();
        var release=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
        if(Convert.ToBoolean(release["draft"])||Convert.ToBoolean(release["prerelease"]))throw new InvalidDataException("This release is not stable.");
        string tag=Convert.ToString(release["tag_name"]);
        Version version;
        if(!tag.StartsWith("v")||!Version.TryParse(tag.Substring(1),out version)||tag!="v"+version)throw new InvalidDataException("Unsupported version tag.");
        r.LatestVersion=version.ToString();
        r.StatusMessage="Installed version "+Theme.AppVersion+" is current.";
        if(version<=new Version(Theme.AppVersion))return r;
        string file="LMT-Setup-"+version+".exe";
        string url="https://github.com/"+repo+"/releases/download/"+tag+"/"+file;
        r.StatusMessage="Version "+version+" is published. A verifiable Windows installer is not available yet.";
        foreach(Dictionary<string,object> asset in (IEnumerable)release["assets"]){
            if(Convert.ToString(asset["name"])!=file||!asset.ContainsKey("digest")||!asset.ContainsKey("size")||
              !String.Equals(Convert.ToString(asset["browser_download_url"]),url,StringComparison.OrdinalIgnoreCase))continue;
            string digest=Convert.ToString(asset["digest"]);
            if(!System.Text.RegularExpressions.Regex.IsMatch(digest,@"\Asha256:[0-9a-fA-F]{64}\z"))continue;
            long bytes=Convert.ToInt64(asset["size"]);
            if(bytes<100000||bytes>1073741824L)continue;
            r.Digest=digest.Substring(7);r.Size=bytes;r.HasUpdate=true;r.DownloadUrl=url;
            r.StatusMessage="LMT "+version+" is available. Download size "+(bytes/1048576.0).ToString("0.0")+" MB.";
            if(release.ContainsKey("body"))r.ReleaseNotes=Convert.ToString(release["body"]);
            break;
        }
        return r;
    }
    public static UpdateCheckResult CheckGitHubReleases(string repo){
        try{
            using(var info=Request("https://api.github.com/repositories/1503806950").GetResponse())
            using(var details=new StreamReader(info.GetResponseStream())){
                var metadata=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(details.ReadToEnd());
                repo=Convert.ToString(metadata["full_name"]);
                if(Convert.ToInt64(metadata["id"])!=1503806950L || !System.Text.RegularExpressions.Regex.IsMatch(repo,@"\Athe-decrypter/[A-Za-z0-9_.-]+\z"))
                    throw new InvalidDataException("Unexpected release repository.");
            }
            using(var response=Request("https://api.github.com/repos/"+repo+"/releases/latest").GetResponse())
            using(var reader=new StreamReader(response.GetResponseStream()))return Parse(reader.ReadToEnd(),repo);
        }catch(Exception e){
            var result=new UpdateCheckResult{StatusMessage="Could not check for updates. "+e.Message};
            var web=e as WebException;
            using(var resp=web==null?null:web.Response as HttpWebResponse){
                if(resp!=null && ((int)resp.StatusCode==429||(int)resp.StatusCode==403)){
                    int seconds;
                    if(!int.TryParse(resp.Headers["Retry-After"],out seconds))seconds=300;
                    result.RetryAfterUtc=DateTime.UtcNow.AddSeconds(Math.Max(60,Math.Min(seconds,3600)));
                }
            }
            return result;
        }
    }
    public static void Verify(Stream data,UpdateCheckResult release){
        if(data.Length!=release.Size)throw new InvalidDataException("The download is incomplete.");
        using(var algorithm=SHA256.Create()){
            string actual=BitConverter.ToString(algorithm.ComputeHash(data)).Replace("-","");
            if(!string.Equals(actual,release.Digest,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Installer checksum mismatch. The file was discarded.");
        }
    }
    public static string Download(UpdateCheckResult release,Action<int> progress){
        if(release==null||!release.HasUpdate)throw new InvalidOperationException("Check for updates first.");
        string path=Path.Combine(Path.GetTempPath(),"LMT-"+Guid.NewGuid().ToString("N")+".exe");
        try{
            using(var response=Request(release.DownloadUrl).GetResponse())
            using(var input=response.GetResponseStream())
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                if(response.ResponseUri.Scheme!="https")throw new InvalidDataException("An HTTPS download is required.");
                var buffer=new byte[65536];int n,prev=-1;
                while((n=input.Read(buffer,0,buffer.Length))>0){
                    if(output.Length+n>release.Size)throw new InvalidDataException("Unexpected installer size.");
                    output.Write(buffer,0,n);
                    int pct=(int)(100*output.Length/release.Size);
                    if(pct!=prev){progress(pct);prev=pct;}
                }
                output.Position=0;Verify(output,release);
            }
            return path;
        }catch{if(File.Exists(path))File.Delete(path);throw;}
    }
 }
}