using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Velopack;
using Velopack.Locators;

namespace Bwaa
{
    internal sealed class PetUpdates : IDisposable
    {
        internal static bool Restarted;
        readonly SignedGithubFeed source;
        readonly UpdateManager manager;
        readonly string packages,receipt,disabled;
        readonly System.Threading.Timer timer;
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        volatile string status="等待后台检查";
        volatile bool automatic;
        int checking;
        static readonly TimeSpan interval=TimeSpan.FromHours(6);
        static readonly TimeSpan never=Timeout.InfiniteTimeSpan;

        internal static PetUpdates Open()
        {
            try
            {
                var feed=new SignedGithubFeed();
                var mgr=new UpdateManager(feed,new UpdateOptions { MaximumDeltasBeforeFallback=0 });
                if(mgr.IsInstalled && !mgr.IsPortable && mgr.AppId==SignedGithubFeed.Id)
                    return new PetUpdates(feed,mgr,VelopackLocator.Current.PackagesDir);
            }
            catch(Exception) { /* Update issues must not block normal startup. */ }
            return null;
        }

        PetUpdates(SignedGithubFeed feed,UpdateManager mgr,string dir)
        {
            source=feed;
            manager=mgr;
            packages=dir;
            receipt=Path.Combine(dir,"Bwaa.pending.json");
            disabled=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                  "Bwaa","updates.off");
            automatic=!File.Exists(disabled);
            if(!automatic) status="仅手动检查";
            timer=new System.Threading.Timer(delegate { if(automatic) Check(); },null,never,never);
        }

        // Called exactly once by the first instance before creating any UI.
        internal bool ApplyPending()
        {
            if(Restarted) return false;
            try
            {
                var pending=manager.UpdatePendingRestart;
                if(pending==null || !File.Exists(receipt)) return false;
                var signed=SignedGithubFeed.Verify(File.ReadAllText(receipt)).Assets[0];
                if(signed.PackageId!=pending.PackageId || signed.FileName!=pending.FileName ||
                   signed.Version!=pending.Version || signed.Version<=manager.CurrentVersion ||
                   !SignedGithubFeed.Matches(signed,Path.Combine(packages,signed.FileName))) return false;
                manager.WaitExitThenApplyUpdates(pending,true,true);
                return true; // Host will release the singleton and exit immediately.
            }
            catch(Exception) { status="未能应用更新，继续使用当前版本"; return false; }
        }

        internal void Start()
        {
            if(automatic) timer.Change(TimeSpan.FromSeconds(5),interval);
        }

        void Check()
        {
            if(stop.IsCancellationRequested || Interlocked.CompareExchange(ref checking,1,0)!=0) return;
            status="正在检查更新…";
            Task.Run(async delegate {
                try
                {
                    var update=await manager.CheckForUpdatesAsync().ConfigureAwait(false);
                    if(stop.IsCancellationRequested) return;
                    if(update==null)
                    {
                        status="已是最新版本";
                        return;
                    }
                    var target=update.TargetFullRelease;
                    var file=Path.Combine(packages,target.FileName);
                    // Velopack skips existing files. Repair only a corrupt copy
                    // of the exact signed target, never the running version.
                    if(File.Exists(file) && !SignedGithubFeed.Matches(target,file)) File.Delete(file);
                    status="正在后台下载…";
                    await manager.DownloadUpdatesAsync(update,null,stop.Token).ConfigureAwait(false);
                    if(!SignedGithubFeed.Matches(target,file)) throw new InvalidDataException();
                    File.WriteAllText(receipt+".tmp",source.Manifest,new UTF8Encoding(false));
                    if(File.Exists(receipt)) File.Replace(receipt+".tmp",receipt,null);
                    else File.Move(receipt+".tmp",receipt);
                    status="已下载，下次启动自动更新";
                }
                catch(Exception) { status="更新检查未完成，可稍后重试"; }
                finally { Interlocked.Exchange(ref checking,0); }
            });
        }

        internal ToolStripMenuItem CreateMenu()
        {
            var root=new ToolStripMenuItem("软件更新");
            var version=root.DropDownItems.Add("当前版本  v"+Application.ProductVersion);
            version.Enabled=false;
            var line=root.DropDownItems.Add(status);
            line.Enabled=false;
            root.DropDownItems.Add(new ToolStripSeparator());
            var auto=new ToolStripMenuItem("自动下载更新"){ Checked=automatic };
            root.DropDownItems.Add(auto);
            auto.Click+=delegate {
                try
                {
                    if(automatic)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(disabled));
                        File.WriteAllText(disabled,"off");
                        timer.Change(never,never);
                    }
                    else File.Delete(disabled);
                    automatic=!automatic;
                    auto.Checked=automatic;
                    if(automatic) Start();
                    if(checking==0 && manager.UpdatePendingRestart==null)
                        status=automatic ? "等待后台检查" : "仅手动检查";
                }
                catch(Exception) { status="无法保存自动更新设置"; }
            };
            var manual=root.DropDownItems.Add("检查更新",null,delegate { Check(); });
            root.DropDownItems.Add("查看更新记录",null,delegate {
                try { Process.Start(new ProcessStartInfo(SignedGithubFeed.Releases){UseShellExecute=true}); }
                catch(Exception) { status="无法打开浏览器"; }
            });
            var refresh=new System.Windows.Forms.Timer { Interval=400 };
            EventHandler sync=delegate { line.Text=status; manual.Enabled=checking==0; };
            refresh.Tick+=sync;
            root.DropDownOpened+=delegate { sync(null,null); refresh.Start(); };
            root.DropDownClosed+=delegate { refresh.Stop(); };
            root.Disposed+=delegate { refresh.Dispose(); };
            return root;
        }
        public void Dispose()
        {
            timer.Dispose();
            stop.Cancel();
        }
    }
}
