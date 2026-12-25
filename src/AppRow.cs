using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Fish
{
    internal sealed class AppRow
    {
        internal string PathName, Name;
        internal Border Container;
        internal CheckBox Toggle;
        internal MenuItem Forget;
        TextBlock status;
        static SolidColorBrush BrushOf(string color)
        {
            SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            b.Freeze();
            return b;
        }
        static readonly SolidColorBrush secondary = BrushOf("#6C808E"), active = BrushOf("#008274"),
           warning = BrushOf("#AD590F"), hover = BrushOf("#F4FAFA"), separator = BrushOf("#EFF2F4");

        static string Label(string path)
        {
            string file = Path.GetFileNameWithoutExtension(path);
            switch (file.ToLowerInvariant())
            {
                case "explorer": return "文件资源管理器";
                case "weixin": case "wechat": return "微信";
                case "doubao": return "豆包";
                case "notepad": return "记事本";
                case "taskmgr": return "任务管理器";
                case "msedge": return "Microsoft Edge";
                case "chrome": return "Google Chrome";
                case "qqmusic": return "QQ 音乐";
                case "cloudmusic": return "网易云音乐";
            }
            try
            {
                string desc = FileVersionInfo.GetVersionInfo(path).FileDescription;
                if (!String.IsNullOrWhiteSpace(desc)) return desc.Trim();
            }
            catch (Exception) { }
            return file;
        }

        internal static BitmapSource Bitmap(System.Drawing.Icon icon)
        {
            BitmapSource img = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            img.Freeze();
            return img;
        }

        internal AppRow(Window owner, string path, bool enabled)
        {
            PathName = path;
            Name = Label(path);
            Container = new Border { BorderThickness = new Thickness(0,0,0,1), BorderBrush = separator,
                Height=60, Padding=new Thickness(20,0,9,0), Background=Brushes.Transparent };
            Container.MouseEnter += delegate { Container.Background=hover; };
            Container.MouseLeave += delegate { Container.Background=Brushes.Transparent; };
            ContextMenu context = new ContextMenu();
            Forget = new MenuItem { Header="移除已保存的设置" };
            context.Items.Add(Forget);
            Container.ContextMenu=context;
            Grid grid = new Grid();
            Container.Child=grid;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(42) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(170) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(82) });
            Image icon = new Image { Width=28, Height=28, HorizontalAlignment=HorizontalAlignment.Left };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            try
            {
                using (System.Drawing.Icon raw = System.Drawing.Icon.ExtractAssociatedIcon(path))
                    icon.Source=Bitmap(raw);
            }
            catch (Exception) { icon.Source=Bitmap(System.Drawing.SystemIcons.Application); }
            grid.Children.Add(icon);
            StackPanel info = new StackPanel { VerticalAlignment=VerticalAlignment.Center, ToolTip=path, Margin=new Thickness(0,0,12,0) };
            info.Children.Add(new TextBlock { Text=Name, FontWeight=FontWeights.SemiBold, FontSize=14,
                TextTrimming=TextTrimming.CharacterEllipsis });
            info.Children.Add(new TextBlock { Text=Path.GetFileName(path), FontSize=12, Foreground=secondary,
                Margin=new Thickness(0,2,0,0), TextTrimming=TextTrimming.CharacterEllipsis });
            Grid.SetColumn(info,1);
            grid.Children.Add(info);
            status = new TextBlock { VerticalAlignment=VerticalAlignment.Center, FontSize=13 };
            Grid.SetColumn(status,2);
            grid.Children.Add(status);
            Toggle = new CheckBox { Style=(Style)owner.Resources["Switch"], IsChecked=enabled,
                VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(Toggle, Name+" 自动隐身");
            Grid.SetColumn(Toggle,3);
            grid.Children.Add(Toggle);
        }

        internal void ShowStatus(int count, int hidden, int minimized, bool blocked, bool paused, bool zoomed)
        {
            bool on = Toggle.IsChecked == true;
            string text;
            if (blocked) text="无法控制";
            else if (count==0) text="等待窗口";
            else if (paused && on) text="已暂停";
            else if (minimized==count) text="已最小化";
            else if (hidden==count) text=count==1 ? "已隐藏" : "已隐藏 " + count + " 个";
            else if (hidden>0) text=String.Format("已隐藏 {0} / {1}", hidden, count);
            else if (zoomed && on) text="已最大化";
            else if (on) text="显示中";
            else text=count+" 个窗口";
            if (status.Text==text) return;
            status.Text=text;
            status.Foreground=blocked || (zoomed && on && hidden==0 && !paused) ? warning :
                on && count>0 && !paused && minimized!=count ? active : secondary;
            status.ToolTip=blocked ? "请检查目标程序权限是否更高，或是否拦截了窗口操作。" :
                zoomed ? "最大化时鼠标很难移出，建议将窗口还原为普通大小。" :
                count==0 ? "启动此应用的普通窗口后会自动识别。" : null;
        }
    }
}
