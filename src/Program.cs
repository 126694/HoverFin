using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Fish
{
    internal class Settings
    {
        internal static readonly StringComparer Comparer=StringComparer.OrdinalIgnoreCase;
        internal readonly HashSet<string> Enabled=new HashSet<string>(Comparer), Saved=new HashSet<string>(Comparer);
        internal bool Running=true;
        internal int Delay=200;
        internal static readonly int[] Options={0,100,200,300,500,800,1000,1500,2000};
        internal string FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"YinShenYu","settings.txt");
        internal void Load()
        {
            if (!File.Exists(FileName)) return;
            foreach (string line in File.ReadAllLines(FileName))
            {
                int d;
                if (line=="paused") Running=false;
                if (line.StartsWith("delay=") && int.TryParse(line.Substring(6), out d) && Options.Contains(d)) Delay=d;
                if (!line.StartsWith("+") && !line.StartsWith("-")) continue;
                string path=line.Substring(1);
                if (path.IndexOfAny(Path.GetInvalidPathChars())>=0 || !Path.IsPathRooted(path) || !Native.CanSelect(path)) continue;
                Saved.Add(path);
                if (line[0]=='+') Enabled.Add(path);
            }
        }
        internal void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            List<string> lines=new List<string>{ Running ? "running" : "paused", "delay="+Delay };
            lines.AddRange(Saved.Select(p=>(Enabled.Contains(p)?"+":"-")+p));
            string tmp=FileName+".tmp";
            File.WriteAllLines(tmp,lines,Encoding.UTF8);
            if (File.Exists(FileName)) File.Replace(tmp,FileName,null);
            else File.Move(tmp,FileName);
        }
    }

    internal sealed class PanelApp
    {
        readonly Engine engine = new Engine();
        readonly Settings opt;
        readonly Dictionary<string, AppRow> list=new Dictionary<string, AppRow>(Settings.Comparer);
        readonly DispatcherTimer scan=new DispatcherTimer(), tick=new DispatcherTimer(), status=new DispatcherTimer();
        readonly Forms.NotifyIcon tray=new Forms.NotifyIcon();
        readonly Forms.ToolStripMenuItem pauseItem=new Forms.ToolStripMenuItem();
        readonly System.Drawing.Icon icon;
        List<Candidate> windows=new List<Candidate>();
        internal readonly Window Panel;
        readonly CheckBox master;
        readonly TextBox search;
        readonly StackPanel rows;
        bool quitting, hotkey, tipShown, saveError;
        IntPtr handle;
        T Find<T>(string name) where T:class { return (T)Panel.FindName(name); }
        TextBlock Text(string name) { return Find<TextBlock>(name); }
        Button Btn(string name) { return Find<Button>(name); }

        internal PanelApp(Settings options)
        {
            opt=options;
            using (Stream stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                Panel=(Window)XamlReader.Load(stream);
            Panel.Height=Math.Min(Panel.Height,SystemParameters.WorkArea.Height-24);
            icon=System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
            Panel.Icon=AppRow.Bitmap(icon);
            Find<Image>("Brand").Source=Panel.Icon;
            master=Find<CheckBox>("Master");
            rows=Find<StackPanel>("Rows");
            search=Find<TextBox>("Search");
            master.Click+=delegate { SetMode(master.IsChecked==true); };
            search.TextChanged+=delegate { Filter(); Find<ScrollViewer>("Scroll").ScrollToTop(); };
            Btn("Add").Click+=delegate { Add(); };
            Btn("Refresh").Click+=delegate { Refresh(); };
            Btn("Delay").Click+=delegate { SelectDelay(); };
            Btn("Min").Click+=delegate { Panel.WindowState=System.Windows.WindowState.Minimized; };
            Btn("Close").Click+=delegate { Panel.Close(); };
            Btn("Help").Click+=delegate { Help(); };
            Panel.Closing+=delegate(object sender, System.ComponentModel.CancelEventArgs args)
            {
                if (quitting) return;
                args.Cancel=true;
                Panel.Hide();
                if (!tipShown)
                {
                    tipShown=true;
                    tray.ShowBalloonTip(2500,"隐身鱼已收起","双击托盘图标打开设置，右键可暂停或退出。",Forms.ToolTipIcon.Info);
                }
            };
            Panel.SourceInitialized+=delegate
            {
                handle=new WindowInteropHelper(Panel).Handle;
                HwndSource.FromHwnd(handle).AddHook(Hook);
                hotkey=Native.RegisterHotKey(handle,31,0x4003,0x77);
                if (!hotkey)
                {
                    Text("Shortcut").Text="快捷键被占用，请用托盘菜单暂停";
                    Find<StackPanel>("Keys").Visibility=Visibility.Collapsed;
                }
            };
            Forms.ContextMenuStrip menu=new Forms.ContextMenuStrip();
            menu.Items.Add("打开隐身鱼",null,delegate { Open(); });
            pauseItem.Click+=delegate { SetMode(!opt.Running); };
            menu.Items.Add(pauseItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出并恢复窗口",null,delegate { Shutdown(); Application.Current.Shutdown(); });
            tray.ContextMenuStrip=menu;
            tray.Icon=icon;
            tray.DoubleClick+=delegate { Open(); };
            tray.Visible=true;
            scan.Interval=TimeSpan.FromMilliseconds(1100);
            scan.Tick+=delegate { if (Panel.IsVisible || (opt.Running && opt.Enabled.Count>0)) Refresh(); };
            tick.Interval=TimeSpan.FromMilliseconds(35);
            tick.Tick+=delegate { engine.Tick(); };
            status.Interval=TimeSpan.FromMilliseconds(220);
            status.Tick+=delegate { if (Panel.IsVisible && Panel.WindowState!=System.Windows.WindowState.Minimized) UpdateStatus(); };
            engine.Delay=opt.Delay;
            Text("Duration").Text=DelayText(opt.Delay);
            SetMode(opt.Running,false);
            scan.Start();
            status.Start();
        }

        void Help()
        {
            MessageBox.Show(Panel,
                "1. 打开目标应用旁的开关，同一个程序的所有普通窗口都会生效。也可以点“添加应用”选择 .exe 文件。\n\n"+
                "2. 将目标窗口调整为普通大小。鼠标移出后窗口隐藏，移回原来所在的区域会再次显示。拖动和最小化时暂停处理。\n\n"+
                "3. 点击右上角 × 收起到系统托盘。如果设置面板挡住了目标位置，请先收起面板。多个窗口重叠时建议分开放置。\n\n"+
                "4. 关闭总开关"+(hotkey?"或按 Ctrl + Alt + F8":"")+"可暂停并找回窗口。右键托盘图标可彻底退出。右键应用可移除保存的设置。\n\n"+
                "部分系统、管理员权限或带保护的窗口无法控制。隐身仅影响窗口显示，不提供隐私保护。",
                "使用说明  ·  隐身鱼",MessageBoxButton.OK,MessageBoxImage.Information);
        }

        IntPtr Hook(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled)
        {
            if (msg==0x312 && wParam.ToInt32()==31)
            {
                handled=true;
                SetMode(!opt.Running);
                if (!Panel.IsVisible || Panel.WindowState==System.Windows.WindowState.Minimized)
                    tray.ShowBalloonTip(1500,"隐身鱼",opt.Running?"已恢复自动隐身":"已暂停，窗口已恢复",Forms.ToolTipIcon.Info);
            }
            return IntPtr.Zero;
        }

        void Save()
        {
            try { opt.Save(); saveError=false; }
            catch (Exception e)
            {
                if (!saveError)
                {
                    saveError=true;
                    MessageBox.Show(Panel,"本次设置未能保存到磁盘。\n"+e.Message,"隐身鱼");
                }
            }
        }
        void SetMode(bool run,bool persist=true)
        {
            opt.Running=run;
            master.IsChecked=run;
            Text("Mode").Text=run?"运行中":"已暂停";
            Text("Hint").Text=run?"鼠标移入窗口原位置时显示，移出后自动隐藏。":"已恢复隐藏的窗口，应用选择会保留。";
            pauseItem.Text=run?"暂停并恢复窗口":"继续自动隐身";
            tray.Text=run?"隐身鱼 · 运行中":"隐身鱼 · 已暂停";
            if (!run) engine.RestoreAll();
            Refresh();
            if (persist) Save();
        }
        static string DelayText(int ms) { return ms==0 ? "立即" : (ms>=1000 ? (ms/1000.0)+" 秒" : ms+" 毫秒"); }
        void SelectDelay()
        {
            ContextMenu menu=new ContextMenu { PlacementTarget=Btn("Delay"), Placement=System.Windows.Controls.Primitives.PlacementMode.Top };
            foreach (int v in Settings.Options)
            {
                int ms=v;
                MenuItem item=new MenuItem { Header=DelayText(ms), IsChecked=ms==opt.Delay };
                item.Click+=delegate { engine.Delay=opt.Delay=ms; Text("Duration").Text=DelayText(ms); Save(); };
                menu.Items.Add(item);
            }
            menu.IsOpen=true;
        }

        void Add()
        {
            Microsoft.Win32.OpenFileDialog d=new Microsoft.Win32.OpenFileDialog { Filter="应用程序 (*.exe)|*.exe",Title="选择要自动隐身的应用",CheckFileExists=true };
            if (d.ShowDialog(Panel)!=true) return;
            if (!Native.CanSelect(d.FileName))
            {
                MessageBox.Show(Panel,"无法选择本工具或系统宿主进程。","隐身鱼");
                return;
            }
            search.Clear();
            opt.Saved.Add(d.FileName);
            opt.Enabled.Add(d.FileName);
            Save();
            Refresh();
            list[d.FileName].Container.BringIntoView();
        }

        void Refresh()
        {
            if (quitting) return;
            windows=Native.Scan();
            if (opt.Running) engine.Sync(windows,opt.Enabled);
            tick.IsEnabled=opt.Running && engine.States.Any();
            if (!Panel.IsVisible && Panel.IsLoaded) return;
            HashSet<string> paths=new HashSet<string>(opt.Saved,Settings.Comparer);
            paths.UnionWith(windows.Select(c=>c.Path));
            foreach (string path in list.Keys.Where(p=>!paths.Contains(p)).ToArray())
            {
                rows.Children.Remove(list[path].Container);
                list.Remove(path);
            }
            foreach (string path in paths.OrderByDescending(p=>opt.Enabled.Contains(p)).ThenBy(p=>Path.GetFileName(p)))
            {
                AppRow row;
                if (!list.TryGetValue(path,out row))
                {
                    string key=path;
                    row=new AppRow(Panel,path,opt.Enabled.Contains(path));
                    row.Toggle.Click+=delegate
                    {
                        opt.Saved.Add(key);
                        if (row.Toggle.IsChecked==true) opt.Enabled.Add(key);
                        else opt.Enabled.Remove(key);
                        Save();
                        Refresh();
                    };
                    row.Forget.Click+=delegate
                    {
                        opt.Enabled.Remove(key);
                        opt.Saved.Remove(key);
                        Save();
                        Refresh();
                    };
                    list.Add(path,row);
                    rows.Children.Add(row.Container);
                }
                row.Forget.IsEnabled=opt.Saved.Contains(path);
                row.Toggle.IsChecked=opt.Enabled.Contains(path);
            }
            Filter();
            UpdateStatus();
        }

        void Filter()
        {
            string term=search.Text.Trim();
            Text("Placeholder").Visibility=term.Length==0 ? Visibility.Visible : Visibility.Collapsed;
            int matches=0;
            foreach (AppRow r in list.Values)
            {
                bool match=r.Name.IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0 ||
                    Path.GetFileName(r.PathName).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
                r.Container.Visibility=match ? Visibility.Visible : Visibility.Collapsed;
                if (match) matches++;
            }
            Text("Empty").Text=matches>0 ? "" : term.Length>0 ? "没有匹配的应用" : "启动一个应用，或点击「添加应用」选择程序";
            Text("Count").Text="已选择 "+opt.Enabled.Count+" 个";
        }

        void UpdateStatus()
        {
            foreach (AppRow row in list.Values)
            {
                if (!row.Container.IsVisible && Panel.IsLoaded) continue;
                var states=engine.States.Where(s=>Settings.Comparer.Equals(s.App.Path,row.PathName)).ToArray();
                var handles=windows.Where(c=>Settings.Comparer.Equals(c.Path,row.PathName)).Select(c=>c.Handle)
                    .Union(states.Select(s=>s.H)).ToArray();
                row.ShowStatus(handles.Length,states.Count(s=>s.Hidden),handles.Count(Native.IsIconic),
                    states.Any(s=>s.Blocked),!opt.Running,handles.Any(Native.IsZoomed));
            }
        }

        internal void Open()
        {
            if (quitting) return;
            Panel.Show();
            if (Panel.WindowState==System.Windows.WindowState.Minimized) Panel.WindowState=System.Windows.WindowState.Normal;
            Panel.Activate();
            Native.SetForegroundWindow(handle);
            Refresh();
        }

        internal void Shutdown()
        {
            if (quitting) return;
            quitting=true;
            scan.Stop(); tick.Stop(); status.Stop();
            engine.RestoreAll();
            if (hotkey) Native.UnregisterHotKey(handle,31);
            tray.Visible=false;
            tray.ContextMenuStrip.Dispose();
            tray.Dispose();
            icon.Dispose();
        }
    }

    internal static class Program
    {
        [STAThread] static void Main(string[] args)
        {
            if (Engine.HandleGuard(args)) return;
            bool first;
            using (var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\YinShenYu.Open.v1",out first))
            {
                if (!first) { signal.Set(); return; }
                Application app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                PanelApp ui=null;
                try
                {
                    Settings options=new Settings();
                    options.Load();
                    ui=new PanelApp(options);
                    app.SessionEnding+=delegate { ui.Shutdown(); };
                    app.Exit+=delegate { ui.Shutdown(); };
                    var watch=ThreadPool.RegisterWaitForSingleObject(signal,delegate(object state,bool timedOut) {
                        if (!app.Dispatcher.HasShutdownStarted) app.Dispatcher.BeginInvoke(new Action(ui.Open));
                    },null,-1,false);
                    app.Run(ui.Panel);
                    watch.Unregister(null);
                }
                catch (Exception e)
                {
                    if (ui!=null) ui.Shutdown();
                    MessageBox.Show("程序出现错误，已尝试恢复窗口。\n"+e.GetBaseException().Message,"隐身鱼");
                }
                finally { if (ui!=null) ui.Shutdown(); }
            }
        }
    }
}
