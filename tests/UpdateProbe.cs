using System;
using System.IO;
using System.Threading;
using Newtonsoft.Json.Linq;
using Velopack;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace Bwaa
{
    // Test the exact signed release. No installation, API tokens or config changes.
    internal static class UpdateProbe
    {
        static void Reject(string json)
        {
            try { SignedGithubFeed.Verify(json); }
            catch(Exception) { return; }
            throw new Exception("Accepted modified feed");
        }

        static int Main(string[] args)
        {
            try
            {
                var dir=Path.GetFullPath(args[0]);
                string json=File.ReadAllText(Path.Combine(dir,"releases.win.json"));
                var a=SignedGithubFeed.Verify(json).Assets[0];
                string file=Path.Combine(dir,a.FileName);
                if(!SignedGithubFeed.Matches(a,file)) throw new Exception("Package mismatch");
                foreach(var change in new[] {"PackageId","Version","FileName","Type","Size","SHA256"})
                {
                    var doc=JObject.Parse(json);
                    var asset=doc["Assets"][0];
                    if(change=="Size") asset[change]=a.Size+1;
                    else if(change=="SHA256") asset[change]=new string('1',64);
                    else if(change=="Type") asset[change]="Delta";
                    else if(change=="Version") asset[change]="99.0.1";
                    else if(change=="FileName") asset[change]="../"+a.FileName;
                    else asset[change]="Other";
                    Reject(doc.ToString());
                }
                var broken=JObject.Parse(json);
                broken["BwaaSignature"]=Convert.ToBase64String(new byte[64]);
                Reject(broken.ToString());
                broken.Remove("BwaaSignature");
                Reject(broken.ToString());
                if(SignedGithubFeed.Matches(a,Path.Combine(dir,"releases.win.json")))
                    throw new Exception("Accepted incorrect local bytes");
                Console.WriteLine("PASS signed package {0} and 9 negative cases",a.FileName);
                if(args.Length>1 && args[1]=="--online")
                {
                    var src=new SignedGithubFeed();
                    var logger=Velopack.Logging.NullVelopackLogger.Instance;
                    var release=src.GetReleaseFeed(logger,SignedGithubFeed.Id,"win",null,null).GetAwaiter().GetResult().Assets[0];
                    if(release.SHA256!=a.SHA256 || release.Version!=a.Version) throw new Exception("Stale GitHub feed");
                    string copy=Path.Combine(dir,"checked.bin");
                    src.DownloadReleaseEntry(logger,release,copy,delegate {},CancellationToken.None).GetAwaiter().GetResult();
                    if(!SignedGithubFeed.Matches(release,copy)) throw new Exception("GitHub asset mismatch");
                    File.Delete(copy);
                    Console.WriteLine("PASS GitHub Latest index, signed asset and SHA256 via client");
                }
                return 0;
            }
            catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
