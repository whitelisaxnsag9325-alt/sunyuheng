using System;
using System.IO;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Velopack;
using Velopack.Logging;
using Velopack.Sources;

namespace Bwaa
{
    // Use only the public GitHub Release marked Latest. No token, machine
    // identifier, version query parameters or input data are sent.
    internal sealed class SignedGithubFeed : SimpleWebSource
    {
        internal const string Id="BwaaDesktop";
        internal const string Releases="https://github.com/whitelisaxnsag9325-alt/sunyuheng/releases";
        const string Root=Releases+"/latest/download/";
        const string PublicKey="RUNTMSAAAAA/uwoYk3sIgyg7OnMyVtEV0tAEsb8WklheopDqL5sJMDBiHvL2EVg1iHKDHf1p5M0YdWi53EqssNogjX01FSmH";
        internal string Manifest { get; private set; }

        internal SignedGithubFeed() : base(Root,null,2) {}

        public override async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger,
            string appId,string channel,Guid? stagingId,VelopackAsset latestLocalRelease)
        {
            string json=await Downloader.DownloadString(Root+"releases.win.json",null,.5).ConfigureAwait(false);
            var feed=Verify(json);
            Manifest=json;
            return feed;
        }

        // Bind package ID, version, name and bytes to the publishing key.
        internal static VelopackAssetFeed Verify(string json)
        {
            if(String.IsNullOrEmpty(json) || json.Length>65536) throw new InvalidDataException();
            var feed=VelopackAssetFeed.FromJson(json);
            if(feed.Assets==null || feed.Assets.Length!=1) throw new InvalidDataException();
            var a=feed.Assets[0];
            if(a==null || a.PackageId!=Id || a.Type!=VelopackAssetType.Full || a.Version==null ||
               !Regex.IsMatch(a.Version.ToString(),@"\A[0-9]+\.[0-9]+\.[0-9]+\z") ||
               a.FileName!=Id+"-"+a.Version+"-full.nupkg" || a.Size<=0 ||
               !Regex.IsMatch(a.SHA256??"", @"\A[0-9a-fA-F]{64}\z"))
                throw new InvalidDataException("Unexpected update package.");
            var bytes=Encoding.UTF8.GetBytes(String.Join("\n",new[] { "Bwaa.Update.1",a.PackageId,
                a.Version.ToString(),a.FileName,a.Size.ToString(CultureInfo.InvariantCulture),a.SHA256.ToUpperInvariant() }));
            var signature=Convert.FromBase64String((string)JObject.Parse(json)["BwaaSignature"] ?? "");
            using(var key=CngKey.Import(Convert.FromBase64String(PublicKey),CngKeyBlobFormat.EccPublicBlob))
            using(var verifier=new ECDsaCng(key))
            {
                verifier.HashAlgorithm=CngAlgorithm.Sha256;
                if(!verifier.VerifyData(bytes,signature)) throw new InvalidDataException("Untrusted update.");
            }
            return feed;
        }

        internal static bool Matches(VelopackAsset asset,string path)
        {
            if(!File.Exists(path)) return false;
            using(var input=File.OpenRead(path))
            using(var hash=SHA256.Create())
                return input.Length==asset.Size && String.Equals(asset.SHA256,
                    BitConverter.ToString(hash.ComputeHash(input)).Replace("-",""),StringComparison.OrdinalIgnoreCase);
        }
    }
}
