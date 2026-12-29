using System.Drawing;
using System.Windows.Forms;
using AnbyHub;

namespace PhoneBox.Agent;

// Keep the desktop surface usable without USB, the web service or a WebView.
internal sealed partial class Center : Form
{
    private static readonly Color Ink=Color.FromArgb(20,53,49), Dim=Color.FromArgb(75,105,100),
        Jade=Color.FromArgb(0,118,99), Sea=Color.FromArgb(13,51,47), Mint=Color.FromArgb(215,248,237),
        Paper=Color.FromArgb(241,247,245);
    private readonly System.Windows.Forms.Timer tick = new(){Interval=1600};
    private readonly Dictionary<(float,bool),Font> fonts=[];
    private readonly Font symbols=new("Segoe MDL2 Assets",12,FontStyle.Regular,GraphicsUnit.Point);
    private readonly Button[] tabs=new Button[Names.Length];
    private readonly Panel dashboard;
    private WorkbenchPage? board;
    private readonly Label[] titles=new Label[4], notes=new Label[4];
    private readonly Button[] actions=new Button[4];
    private readonly string[] commands=new string[4];
    private readonly Label heading, intro, foot;
    private readonly Bitmap mark;
    private int current, displayed=-1;
    private const int AiTab=3;
    private static readonly string[] Names=["总览","桌宠","副屏","AI 工作台","联动","系统与诊断"];
    private static readonly string[] NavMarks=["\uE80F","\uE8D4","\uE8EA","\uE945","\uE71B","\uE713"];

    private Font Face(float size, bool bold=false)
    {
        if(!fonts.TryGetValue((size,bold),out var face))
            fonts[(size,bold)]=face=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Point);
        return face;
    }
    private static Label Line(Control parent, int x,int y,int w,int h,string text,Font face,Color color)
    {
        var l=new Label{Text=text,ForeColor=color,Font=face,TextAlign=ContentAlignment.MiddleLeft,
            AutoEllipsis=true,UseMnemonic=false,Bounds=new Rectangle(x,y,w,h)};
        parent.Controls.Add(l);
        return l;
    }
    private static Button ActionButton(Control parent,int x,int y,int width,int height,Font font, Action click)
    {
        var b=new Button{FlatStyle=FlatStyle.Flat,Font=font,Bounds=new Rectangle(x,y,width,height),UseVisualStyleBackColor=false,
            Cursor=Cursors.Hand,ForeColor=Jade,BackColor=Mint};
        b.FlatAppearance.BorderSize=0;
        b.Click+=(_,_)=>click();parent.Controls.Add(b);return b;
    }
    internal Center(Icon icon)
    {
        SuspendLayout();
        Text="安比助手  ·  Anby Hub"; Icon=icon;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;BackColor=Paper;ClientSize=new Size(960,548);
        AutoScroll=true;
        var normal=Face(10);var small=Face(9);var title=Face(11,true);
        var rail=new Panel{BackColor=Sea,Bounds=new Rectangle(0,0,183,548)};
        Controls.Add(rail);
        using(var stream=AppPaths.Resource("center/anby-panel.png")!)
        using(var source=Image.FromStream(stream))mark=new Bitmap(source,46,46);
        rail.Controls.Add(new PictureBox{Image=mark,Bounds=new Rectangle(19,26,46,46),SizeMode=PictureBoxSizeMode.Zoom});
        Line(rail,74,25,104,26,"安比助手",Face(12,true),Color.White);
        Line(rail,75,51,100,21,"ANBY HUB",Face(8,true),Color.FromArgb(109,228,193));
        for(int i=0;i<tabs.Length;i++)
        {
            int index=i;
            var btn=tabs[i]=ActionButton(rail,12,100+i*55,159,44,normal,()=>{current=index;UpdateState();});
            btn.Text=Names[i];btn.TextAlign=ContentAlignment.MiddleLeft;
            btn.Padding=new Padding(37,0,0,0);
            btn.Paint+=(_,e)=>TextRenderer.DrawText(e.Graphics,NavMarks[index],symbols,
                new Rectangle(0,0,btn.Width/4,btn.Height),btn.ForeColor,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
        }
        Line(rail,24,492,147,32,"Windows   /   v"+AppPaths.ProductVersion,small,Color.FromArgb(166,211,201));
        dashboard=new Panel{Bounds=new Rectangle(183,0,777,548)};
        Controls.Add(dashboard);
        heading=Line(dashboard,24,17,727,40,"",Face(17,true),Ink);
        intro=Line(dashboard,26,59,727,25,"",normal,Dim);
        for(int i=0;i<4;i++)
        {
            int index=i;
            var tile=new Panel{BackColor=Color.White,Bounds=new Rectangle(25,102+97*i,727,86)};
            dashboard.Controls.Add(tile);
            titles[i]=Line(tile,18,12,559,29,"",title,Ink);
            notes[i]=Line(tile,19,43,559,26,"",small,Dim);
            actions[i]=ActionButton(tile,588,23,119,40,small,()=>Hub.Command(commands[index]));
        }
        foot=Line(dashboard,25,493,727,35,"",small,Dim);
        tick.Tick+=(_,_)=>UpdateState();
        Resize+=ViewAvailabilityChanged;
        VisibleChanged+=ViewAvailabilityChanged;
        ResumeLayout(true);
    }
    private void ViewAvailabilityChanged(object? sender,EventArgs args)
    {
        if(Disposing || IsDisposed)return;
        tick.Enabled=Visible && WindowState!=FormWindowState.Minimized;
        if(tick.Enabled)UpdateState();
        else board?.ActivateView(false);
    }
    internal void OpenWorkbench()
    {
        current=AiTab;
        board?.Overview();
        UpdateState();
    }
    private void Row(int i,string title,string note,string text="",string cmd="",bool enable=true)
    {
        titles[i].Text=title;notes[i].Text=note;actions[i].Text=text;commands[i]=cmd;
        actions[i].Visible=text.Length>0;actions[i].Enabled=enable;
    }
    internal void UpdateState()
    {
        if(IsDisposed || Disposing) return;
        if(displayed!=current)
        {
            if(current==AiTab && board==null)
            {
                // The dashboard may already have been scaled by WinForms before the first visit.
                var page=new WorkbenchPage(this){Visible=false,Size=new Size(777,548)};
                if(page.Size!=dashboard.Size)page.Scale(new SizeF(dashboard.Width/777f,dashboard.Height/548f));
                page.Bounds=dashboard.Bounds;
                Controls.Add(page);
                board=page;
            }
            displayed=current;
            for(int i=0;i<tabs.Length;i++)
            {
                tabs[i].BackColor=current==i?Mint:Sea; tabs[i].ForeColor=current==i?Jade:Color.White;
            }
            dashboard.Visible=current!=AiTab;
            if(board!=null)board.Visible=current==AiTab;
        }
        board?.ActivateView(current==AiTab && Visible && WindowState!=FormWindowState.Minimized);
        if(current==AiTab)return;
        bool pet=PetModule.Running, panel=Hub.Ready, visible=PetModule.Visible;
        var state=Hub.PanelText;
        heading.Text=Names[current];
        string game=Hub.Frames.CurrentGame??"等待游戏进入前台";
        string frame=Hub.Frames.CurrentGame==null?"空闲时不启动 PresentMon":
            (Hub.Frames.PetWanted && Hub.Frames.PanelWanted?"桌宠与副屏共用一路":Hub.Frames.PanelWanted?"副屏采集中":"桌宠采集中")
            +"    "+(PetModule.LastFrameText??"");
        void Pet(int i)=>Row(i,"安比桌宠",pet?(visible?"运行中  ·  桌面可见":"运行中  ·  已隐藏"):"已停用，副屏仍可独立使用",pet?"停用桌宠":"启用桌宠",pet?"--pet-off":"--pet-on");
        void PanelRow(int i)=>Row(i,"A96 副屏",state+"  ·  "+Hub.Phone,panel?"停用副屏":state=="启动失败"?"重试":"启用副屏",panel?"--panel-off":"--panel-on",state is not ("正在启动" or "正在停止"));
        void PetFrame(int i)=>Row(i,"桌宠帧率",Hub.Pref.PetFrames?"已开启  ·  按前台游戏采集":"已关闭  ·  不影响 A96 游戏页",Hub.Pref.PetFrames?"关闭帧率":"开启帧率","--frames");
        void Details(int i)=>Row(i,"副屏控制中心","USB、首页卡片、亮度、游戏及按键设置","详细设置","--panel-settings",panel);
        switch(current)
        {
            case 0:
                intro.Text="桌宠与副屏可以单独启停。关闭此窗口后，助手留在托盘。";
                Pet(0);PanelRow(1);Row(2,game,frame);
                Row(3,"硬件监测",!panel?"副屏服务未运行":AnbyDemand.Sleeping?"已休眠  ·  等待设备连接":$"硬件刷新间隔 {AnbyActivity.SampleMs/1000} 秒  ·  USB 优先","详细设置","--panel-settings",panel);
                break;
            case 1:
                intro.Text="隐藏时保留桌宠服务与提醒，停用时释放桌宠资源。";
                Pet(0);Row(1,"桌面显示",visible?"桌宠可见":"桌宠未显示",visible?"隐藏桌宠":"显示桌宠","--toggle-visible",pet);
                Row(2,"快捷面板","查看任务、额度和桌宠偏好","打开面板","--pet-settings",pet);
                PetFrame(3);break;
            case 2:
                intro.Text="OPPO A96   /   已信任的设备通过 USB 自动连接。";
                PanelRow(0);Details(1);
                Row(2,"插拔联动","可在详细设置开启插线启动和拔线倒计时退出");
                Row(3,"便签与过境","按电脑时间每日 04:00 更新，离线在重连后补齐");break;
            case 4:
                intro.Text="游戏按前台进程识别，手动时钟优先。";
                Row(0,game,frame);PetFrame(1);Details(2);
                Row(3,"额度与任务","桌宠和副屏共用查询结果，两个模块仍可单独运行","AI 工作台","--workbench");break;
            default:
                intro.Text="安比助手  ·  Windows x64  ·  v"+AppPaths.ProductVersion;
                try {bool start=Hub.Startup();Row(0,"登录启动",start?"已开启，登录后在后台运行":"已关闭",start?"关闭自启":"开启自启","--startup-toggle");}
                catch{Row(0,"登录启动","启动项已更改，请检查系统设置");}
                Row(1,"诊断与缓存",AppPaths.CacheRoot,"打开文件夹","--logs");
                Row(2,"程序目录",AppContext.BaseDirectory);
                Row(3,"退出安比助手","同时退出桌宠和副屏，保留当前模块选择","退出全部","--stop");break;
        }
        foot.Text=Hub.LastError is { } error ? "最近异常  ·  "+error:"A96    /    "+Hub.Phone+"          桌宠    /    "+(pet?"已开启":"已停用");
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            tick.Dispose();
            board?.ActivateView(false);
            mark.Dispose();
            symbols.Dispose();
            foreach(var font in fonts.Values)font.Dispose();
            fonts.Clear();
        }
        base.Dispose(disposing);
    }
}
