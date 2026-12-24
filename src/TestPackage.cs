// Use the actual shipping assembly, including embedded resources, on an isolated tree.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
class TestPackage
{
    const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    static void Check(bool test,string reason) { if(!test) throw new Exception(reason); }
    [STAThread]
    static int Main(string[] args)
    {
        try { CheckPackage(args); return 0; }
        catch (Exception e) {
            Console.Error.WriteLine(e.GetBaseException().Message);
            Console.Error.WriteLine(e.GetBaseException().StackTrace);
            return 1;
        }
    }
    static void CheckPackage(string[] args)
    {
        var app=new Application();
        string build=AppDomain.CurrentDomain.BaseDirectory;
        var asm=Assembly.LoadFrom(Path.Combine(build,"GenymotionZH.exe"));
        Type installer=asm.GetType("GmZh.Installer",true),shell=asm.GetType("GmZh.Shell",true);
        object ui=Activator.CreateInstance(shell,true);
        Window w=(Window)shell.GetProperty("View",All).GetValue(ui,null);
        var label=(TextBlock)w.FindName("ActionLabel");
        var primary=(Button)w.FindName("Primary");
        shell.GetMethod("Detect",All).Invoke(ui,null);
        Console.WriteLine("Read-only UI: "+((TextBlock)w.FindName("Headline")).Text);
        string session=Path.Combine(build,Guid.NewGuid().ToString("N").Substring(0,16));
        string root=Path.Combine(session,"本地测试 Genymotion");
        string folder=Path.Combine(root,"translations");
        Directory.CreateDirectory(folder);
        try
        {
            foreach(var exe in new[]{"player.exe","genymotion.exe"}) File.WriteAllText(Path.Combine(root,exe),"");
            foreach(var m in new[]{"launchpad","player"})
                File.Copy(Path.Combine(args[0],"translations",m+"_en.qm"),Path.Combine(folder,m+"_en.qm"));
            installer.GetField("RecordsDirectory",All).SetValue(null,Path.Combine(session,"records"));
            shell.GetField("location",All).SetValue(ui,root);
            Action reload=()=>shell.GetMethod("Refresh",All).Invoke(ui,new object[]{false});
            reload();
            Check(label.Text=="一键汉化","Installation not enabled");
            var dispatcher=Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,primary));
            DateTime deadline=DateTime.UtcNow.AddSeconds(12);
            while(!primary.IsEnabled && DateTime.UtcNow<deadline) {
                dispatcher.Invoke(DispatcherPriority.Background,new Action(()=>{})); Thread.Sleep(10);
            }
            Check(primary.IsEnabled && label.Text=="恢复原状","Action failed");
            foreach(var m in new[]{"launchpad","player"}) {
                var name=m+"_zh_cn.qm";
                Check(File.ReadAllBytes(Path.Combine(folder,name)).SequenceEqual(File.ReadAllBytes(Path.Combine(build,name))),"Mismatched resource");
            }
            // The shell must keep the engine's detail even if the version matches.
            var state=installer.GetMethod("Inspect",All).Invoke(null,new object[]{root});
            var detail=(TextBlock)w.FindName("Detail");
            Check(detail.Text==(string)state.GetType().GetField("Detail",All).GetValue(state),"Installed detail not preserved");
            installer.GetMethod("Restore",All).Invoke(null,new object[]{root});
            reload();
            Check(label.Text=="一键汉化" && Directory.GetFiles(folder).Length==2,"Restore roundtrip failed");
            Console.WriteLine("PASS shipping assembly: button, bytes, status, restore");
        }
        finally { Directory.Delete(session,true); }
    }
}
