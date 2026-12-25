using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Controls;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.InteropServices;

namespace Fish
{
    static class Tests
    {
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
        static void Check(bool value, string label)
        {
            if (!value) throw new Exception("FAILED: "+label);
            Console.WriteLine("OK "+label);
        }
        static bool Until(Func<bool> condition,int milliseconds=2200)
        {
            Stopwatch watch=Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < milliseconds)
            {
                if (condition()) return true;
                Thread.Sleep(20);
            }
            return condition();
        }
        static string SamplePath=Path.GetFullPath(@"build\Sample.exe");
        static List<Candidate> Matches() {return Native.Scan().Where(c=>c.Path==SamplePath).ToList();}
        static HashSet<string> Selection=new HashSet<string>(Settings.Comparer){ SamplePath };
        static void Crash()
        {
            Engine e=new Engine {Delay=0};
            e.Sync(Matches(),Selection);
            e.Step(new Native.Point(-4000,-4000),1000,false);
            if (!Until(()=>e.States.Count()==2 && e.States.All(s=>!Native.IsWindowVisible(s.H)))) Environment.Exit(1);
            // Simulate abrupt exit without cleanup.
            Environment.Exit(0);
        }
        static void TestWindows()
        {
            Process p=Process.Start(new ProcessStartInfo(SamplePath){UseShellExecute=false});
            Engine e=new Engine();
            List<Candidate> pair=new List<Candidate>();
            try
            {
                Check(Until(()=>(pair=Matches()).Count==2),"discover two independent windows");
                e.Sync(pair,Selection);
                IntPtr a=pair[0].Handle,b=pair[1].Handle;
                Native.Rect bounds;
                Native.Bounds(a,out bounds);
                var inside=new Native.Point(bounds.Left+15,bounds.Top+15);
                var outside=new Native.Point(-4000,-4000);
                e.Step(outside,0,false); e.Step(outside,190,false);
                Check(Native.IsWindowVisible(a)&&Native.IsWindowVisible(b),"delay");
                e.Step(inside,220,false);
                Check(Until(()=>Native.IsWindowVisible(a)&&!Native.IsWindowVisible(b)),"hide only outside");
                e.Sync(Matches(),Selection);
                Check(e.States.Count()==2,"keep hidden handles through rescan");
                e.Step(outside,350,false); e.Step(outside,580,true);
                Check(Native.IsWindowVisible(a),"do not hide during drag");
                e.Step(outside,620,false); e.Step(outside,900,false);
                Check(Until(()=>!Native.IsWindowVisible(a)),"hide after leaving");
                e.Step(inside,1300,false);
                Check(Until(()=>Native.IsWindowVisible(a)&&!Native.IsWindowVisible(b)),"hover restores original window");
                e.Sync(Matches(),new HashSet<string>());
                Check(Until(()=>Native.IsWindowVisible(b)),"disable restores window");
                Native.ShowWindowAsync(a,6);
                Check(Until(()=>Native.IsIconic(a)),"minimize test setup");
                e.Sync(Matches(),Selection);
                e.Step(outside,1600,false); e.Step(outside,1900,false);
                Check(Until(()=>Native.IsIconic(a)&&Native.IsWindowVisible(a)&&!Native.IsWindowVisible(b)),"manual minimize respected");
                e.RestoreAll();
                Native.ShowWindowAsync(a,4);
                Check(Until(()=>Native.IsWindowVisible(b)&&!Native.IsIconic(a)),"pause restores");
                Process crash=Process.Start(new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath,"--crash"){UseShellExecute=false,CreateNoWindow=true});
                Check(crash.WaitForExit(6000)&&crash.ExitCode==0,"test child exited with hidden windows");
                Check(Until(()=>Native.IsWindowVisible(a)&&Native.IsWindowVisible(b)),"watchdog restores after unexpected exit");
            }
            finally
            {
                e.RestoreAll();
                foreach (var c in pair) PostMessage(c.Handle,16,IntPtr.Zero,IntPtr.Zero);
                if (!p.WaitForExit(1000)) p.Kill();
            }
        }
        static bool Pump(Func<bool> condition)
        {
            return Until(delegate
            {
                Application.Current.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(delegate {}));
                return condition();
            },3500);
        }
        static void TestControls(Window w)
        {
            var p=Process.Start(new ProcessStartInfo(SamplePath){UseShellExecute=false});
            try
            {
                StackPanel rows=(StackPanel)w.FindName("Rows");
                Func<CheckBox> sampleToggle=()=>rows.Children.OfType<Border>().Select(r=>(Grid)r.Child)
                    .Where(g=>((StackPanel)g.Children[1]).ToolTip.ToString()==SamplePath)
                    .Select(g=>(CheckBox)g.Children[3]).FirstOrDefault();
                Check(Pump(()=>sampleToggle()!=null),"automatic application discovery");
                var toggle=sampleToggle();
                var pair=Matches();
                Check(pair.Count==2 && toggle.IsChecked==false,"new applications default to off");
                toggle.IsChecked=true;
                toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Check(Pump(()=>pair.Any(c=>!Native.IsWindowVisible(c.Handle))),"application toggle and live pointer polling");
                var master=(CheckBox)w.FindName("Master");
                IntPtr handle=new System.Windows.Interop.WindowInteropHelper(w).Handle;
                PostMessage(handle,0x312,new IntPtr(31),IntPtr.Zero);
                Check(Pump(()=>master.IsChecked==false && pair.All(c=>Native.IsWindowVisible(c.Handle))),"hotkey message pauses and restores");
                PostMessage(handle,0x312,new IntPtr(31),IntPtr.Zero);
                Check(Pump(()=>master.IsChecked==true && pair.Any(c=>!Native.IsWindowVisible(c.Handle))),"hotkey message resumes hiding");
                toggle.IsChecked=false;
                toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Check(Pump(()=>pair.All(c=>Native.IsWindowVisible(c.Handle))),"application toggle restores all instances");
                foreach (var c in pair) PostMessage(c.Handle,16,IntPtr.Zero,IntPtr.Zero);
            }
            finally { if (!p.WaitForExit(1000)) p.Kill(); }
        }
        [STAThread] static int Main(string[] args)
        {
            if (Engine.HandleGuard(args)) return 0;
            if (args.Length==1 && args[0]=="--crash") {Crash();return 0;}
            try
            {
                var opt=new Settings {FileName=Path.GetFullPath(@"build\test-settings.txt"),Running=false,Delay=500};
                opt.Enabled.Add(SamplePath); opt.Saved.Add(SamplePath);
                opt.Save();
                var loaded=new Settings {FileName=opt.FileName}; loaded.Load();
                Check(loaded.Enabled.SetEquals(opt.Enabled)&&!loaded.Running&&loaded.Delay==500,"settings round trip");
                TestWindows();
                var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                var ui=new PanelApp(new Settings { FileName=opt.FileName });
                try
                {
                    Window w=ui.Panel;
                    w.ShowActivated=false; w.ShowInTaskbar=false; w.Opacity=0;
                    w.Show(); w.UpdateLayout();
                    var area=(FrameworkElement)w.Content;
                    var bitmap=new RenderTargetBitmap((int)area.ActualWidth,(int)area.ActualHeight,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(area);
                    var png=new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var file=File.Create(@"build\preview.png")) png.Save(file);
                    var search=(TextBox)w.FindName("Search");
                    search.Text="no-such-app-dummy";
                    Check(((TextBlock)w.FindName("Empty")).Text.Length>0,"WPF panel and filter");
                    search.Clear();
                    TestControls(w);
                    var master=(CheckBox)w.FindName("Master");
                    master.IsChecked=false;
                    master.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    Check(((TextBlock)w.FindName("Mode")).Text=="已暂停","main toggle");
                    ui.Shutdown(); w.Close();
                }
                finally {ui.Shutdown();app.Shutdown();}
                return 0;
            }
            catch (Exception e) {Console.WriteLine(e);return 1;}
        }
    }
}
