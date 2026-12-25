using System;
using System.Drawing;
using System.Windows.Forms;
class Sample:Form
{
    protected override bool ShowWithoutActivation { get { return true; } }
    Sample(int x)
    {
        Text="Window test";
        StartPosition=FormStartPosition.Manual;
        Bounds=new Rectangle(x,120,210,140);
        ShowInTaskbar=true;
        FormBorderStyle=FormBorderStyle.Sizable;
        Opacity=.02;
        var closeTimer=new Timer {Interval=30000};
        closeTimer.Tick+=delegate {Application.Exit();};
        closeTimer.Start();
    }
    [STAThread] static void Main()
    {
        new Sample(340).Show();
        Application.Run(new Sample(40));
    }
}

