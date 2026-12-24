using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms=System.Windows.Forms;
using ShapePath=System.Windows.Shapes.Path;

[assembly: AssemblyTitle("Genymotion 汉化助手")]
[assembly: AssemblyProduct("Genymotion 汉化助手（非官方）")]
[assembly: AssemblyDescription("适用于 Genymotion Desktop 3.12.0 的离线简体中文语言包")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace GmZh
{
    internal static class App
    {
        [STAThread]
        public static int Main()
        {
            try
            {
                var app = new Application();
                var ui = new Shell();
                ui.Detect();
                return app.Run(ui.View);
            }
            catch(Exception e)
            {
                MessageBox.Show("助手无法启动，请检查系统环境。\n\n"+e.GetBaseException().Message,
                    "Genymotion 汉化助手", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }

    internal sealed class Shell
    {
        internal Window View {get; private set;}
        string location;
        Mode mode;
        bool busy;
        readonly Button primary, browse;
        T Get<T>(string id) where T:FrameworkElement {return (T)View.FindName(id);}
        TextBlock Label(string id) {return Get<TextBlock>(id);}

        internal Shell()
        {
            using(Stream src = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
                View = (Window)XamlReader.Load(src);
            primary=Get<Button>("Primary");
            browse=Get<Button>("Browse");
            Get<FrameworkElement>("DragArea").MouseLeftButtonDown+=(s,e)=>{
                if(e.LeftButton==MouseButtonState.Pressed) View.DragMove();
            };
            Get<Button>("MinBtn").Click+=(s,e)=>View.WindowState=WindowState.Minimized;
            Get<Button>("CloseBtn").Click+=(s,e)=>View.Close();
            View.Closing+=(s,e)=>e.Cancel=busy;
            View.PreviewKeyDown+=(s,e)=> {
                if(busy) return;
                if(e.Key==Key.Escape) View.Close();
                if(e.Key==Key.F5) {
                    if(string.IsNullOrEmpty(location)) Detect();
                    else Refresh(false);
                }
            };
            var path=Label("PathLabel");
            path.GotKeyboardFocus+=(s,e)=>{
                var tip=path.ToolTip as ToolTip;
                if(tip!=null && !string.IsNullOrEmpty(location)) tip.IsOpen=true;
            };
            path.LostKeyboardFocus+=(s,e)=>{
                var tip=path.ToolTip as ToolTip;
                if(tip!=null) tip.IsOpen=false;
            };
            path.KeyDown+=(s,e)=>{
                if(e.Key==Key.C && Keyboard.Modifiers==ModifierKeys.Control && !string.IsNullOrEmpty(location)) {
                    try {Clipboard.SetText(location);}
                    catch(System.Runtime.InteropServices.ExternalException) {Warn("剪贴板正忙，请稍后再试。");}
                    e.Handled=true;
                }
            };
            primary.Click+=(s,e)=>RunAction();
            browse.Click+=(s,e)=>SelectFolder();
        }

        internal void Detect()
        {
            location=null;
            try
            {
                string[] folders=Installer.Discover();
                if(folders.Length==1) location=folders[0];
                else if(folders.Length>1) {
                    Present(new Status {Mode=Mode.Missing,Title="找到多个安装目录",
                        Detail="请选择需要汉化的 Genymotion 安装目录。"}, "");
                    return;
                }
            }
            catch(Exception) { location=null; }
            Refresh(false);
        }

        void Refresh(bool restored)
        {
            var state=Installer.Inspect(location);
            if(state.Mode==Mode.Ready) {
                if(restored) {
                    state.Title="已恢复原状";
                    state.Detail="下次启动 Genymotion 时将使用原有语言。";
                }
                else state.Detail="涵盖设备管理器和模拟器工具栏";
            }
            else if(state.Mode==Mode.Running) {
                state.Title="请先退出 Genymotion";
                state.Detail="关闭主程序和正在运行的模拟器后，点击「重新检测」。";
            }
            Present(state,location);
        }

        internal void Present(Status state,string root)
        {
            location=root;
            mode=state.Mode;
            bool undo=mode==Mode.Installed || mode==Mode.Partial;
            bool warning=mode==Mode.Blocked || mode==Mode.Partial;
            bool choose=mode==Mode.Missing;
            bool ready=mode==Mode.Ready;
            var blue=(Brush)View.FindResource("Blue");
            var line=new SolidColorBrush(Color.FromRgb(193,198,212));
            Label("VersionLabel").Text=("Genymotion Desktop "+state.Version).Trim();
            Label("Headline").Text=state.Title;
            Label("Detail").Text=state.Detail;
            Label("Detail").ToolTip=state.Detail;
            Label("PathLabel").Text=string.IsNullOrWhiteSpace(root)?"尚未选择":root;
            var fullPath=Label("PathLabel");
            var oldTip=fullPath.ToolTip as ToolTip;
            if(oldTip!=null) oldTip.IsOpen=false;
            fullPath.Focusable=!string.IsNullOrEmpty(root);
            fullPath.ToolTip=fullPath.Focusable ? new ToolTip {PlacementTarget=fullPath,
                Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,
                Content=new TextBlock {Text=root,MaxWidth=480,TextWrapping=TextWrapping.Wrap}} : null;
            string action=undo?"恢复原状":ready?"一键汉化":choose?"选择目录":"重新检测";
            Label("ActionLabel").Text=action;
            AutomationProperties.SetName(primary,action);
            primary.Foreground=undo?View.Foreground:Brushes.White;
            primary.Background=undo?Brushes.White:blue;
            primary.BorderBrush=undo?line:blue;
            primary.Tag=undo?"outline":"accent";
            Get<ShapePath>("ActionIcon").Data=Geometry.Parse(undo?
                "M6 3 L2 7 L6 11 M2 7 H11 C17 7 17 15 11 15 H6":ready?
                "M9 2 V11 M5 7 L9 11 L13 7 M2 12 V15 H16 V12":choose?
                "M2 14 V4 H7 L9 6 H16 V14 Z":
                "M15 7 A6 6 0 1 0 15 11 M15 3 V7 H11");
            Get<Ellipse>("Badge").Fill=warning?Brushes.Firebrick:blue;
            Get<ShapePath>("BadgeMark").Data=Geometry.Parse(warning?
                "M9 3 V10 M9 13 V14":mode==Mode.Installed?
                "M4 9 L7.5 12.5 L14 5.5":"M3 6.5 H15 L12 3.5 M15 11.5 H3 L6 14.5");
            Label("Hint").Text=undo?"恢复时仅移除本工具添加的语言包":
                ready?"仅添加语言包，随时可恢复":mode==Mode.Running?"助手不会强制关闭程序":"仅支持 3.12.0 版及简体中文环境";
        }

        sealed class Owner : Forms.IWin32Window
        {
            public IntPtr Handle {get; private set;}
            internal Owner(Window view){Handle=new WindowInteropHelper(view).Handle;}
        }

        void SelectFolder()
        {
            if(busy) return;
            try {
                using(var dialog=new Forms.FolderBrowserDialog()) {
                    dialog.Description="选择 Genymotion 的安装目录（含 genymotion.exe）";
                    dialog.ShowNewFolderButton=false;
                    if(!string.IsNullOrEmpty(location) && Directory.Exists(location))
                        dialog.SelectedPath=location;
                    if(dialog.ShowDialog(new Owner(View))==Forms.DialogResult.OK) {
                        location=dialog.SelectedPath;
                        Refresh(false);
                    }
                }
            } catch(Exception ex) { Warn(ex.Message); }
        }

        void Warn(string message)
        {
            MessageBox.Show(View,message,View.Title,MessageBoxButton.OK,MessageBoxImage.Warning);
        }

        async void RunAction()
        {
            if(busy) return;
            if(mode==Mode.Missing) {SelectFolder();return;}
            if(mode==Mode.Blocked||mode==Mode.Running) {Refresh(false);return;}
            bool undo=mode!=Mode.Ready;
            if(undo && MessageBox.Show(View,"将从以下目录移除本助手添加且校验通过的语言包。\n\n"+
                location+"\\translations\n\nlaunchpad_zh_cn.qm\nplayer_zh_cn.qm\n\n原有文件和虚拟设备将保留。确定恢复吗？",
                "恢复原状",MessageBoxButton.OKCancel,MessageBoxImage.Question, MessageBoxResult.Cancel)!=MessageBoxResult.OK) return;
            busy=true;
            primary.IsEnabled=browse.IsEnabled=false;
            Label("ActionLabel").Text=undo?"正在恢复":"正在安装";
            try {
                await Task.Run(()=> {
                    if(undo) Installer.Restore(location);
                    else Installer.Install(location);
                });
                Refresh(undo);
                if(undo && mode!=Mode.Ready && mode!=Mode.Partial)
                    MessageBox.Show(View,"已清理可核实的语言包。请查看当前目录状态。",View.Title);
            } catch(Exception ex) {
                Refresh(false);
                Warn(ex.Message);
            } finally {
                busy=false;
                primary.IsEnabled=browse.IsEnabled=true;
            }
        }
    }
}
