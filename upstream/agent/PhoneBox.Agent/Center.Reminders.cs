using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using AnbyHub;

namespace PhoneBox.Agent;

internal sealed partial class Center
{
    private sealed partial class WorkbenchPage
    {
        // Create the four keyboard-accessible switches only on the first settings visit.
        // The explanatory rows use one paint surface and do not need a timer or AI data.
        private sealed class ReminderPanel : Panel
        {
            private static readonly (string Title,string Hint)[] Rows=
            [
                ("等待确认时提醒","同一项只提醒一次。关闭提醒后仍可在工作台查看待办"),
                ("任务结束时提醒","包括完成、失败与中断。关闭后仍会记录最近动态"),
                ("额度不足提醒","每组额度在重置前低于 20% 和 5% 时分别提醒一次"),
                ("A96 前台优先","副屏离线时由已开启的桌宠提示。关闭此项后优先由桌宠提示"),
                ("游戏、全屏、时钟与编辑期间","保留待办和动态，不切换页面或抢占焦点")
            ];
            private readonly WorkbenchPage board;
            private readonly CheckBox[] switches=new CheckBox[4];
            private ReminderOptions? shown;

            internal ReminderPanel(WorkbenchPage owner)
            {
                board=owner;
                DoubleBuffered=ResizeRedraw=true;
                BackColor=Paper;
                Bounds=new Rectangle(owner.banner.Left,owner.banner.Top,owner.banner.Width,owner.ScaleY(390));
                AccessibleRole=AccessibleRole.Grouping;
                AccessibleName="提醒设置";
                AccessibleDescription=Rows[^1].Title+"保持静默。"+Rows[^1].Hint;
                for(int i=0;i<switches.Length;i++)
                {
                    int index=i;
                    var toggle=switches[i]=new CheckBox
                    {
                        Appearance=Appearance.Button,AutoCheck=false,AutoSize=false,
                        FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
                        TextAlign=ContentAlignment.MiddleCenter,Cursor=Cursors.Hand,
                        TabIndex=i,Font=owner.normal,AccessibleName=Rows[i].Title,
                        AccessibleDescription=Rows[i].Hint,Bounds=Box(604,20+78*i,102,38)
                    };
                    toggle.FlatAppearance.BorderSize=0;
                    toggle.FlatAppearance.CheckedBackColor=Mint;
                    toggle.Click+=(_,_)=>Toggle(index);
                    Controls.Add(toggle);
                }
                owner.Controls.Add(this);
            }

            private void Toggle(int index)
            {
                var current=Hub.Reminders;
                var next=index switch
                {
                    0=>current with { Waiting=!current.Waiting },
                    1=>current with { Completion=!current.Completion },
                    2=>current with { LowQuota=!current.LowQuota },
                    _=>current with { PhoneFirst=!current.PhoneFirst }
                };
                try
                {
                    Hub.SaveReminders(next);
                    UpdateOptions(true);
                }
                catch(Exception)
                {
                    // Do not show a pending selection as saved when writing the file failed.
                    UpdateOptions(true);
                    board.observed.ForeColor=Red;
                    board.observed.Text="设置保存失败，请检查写入权限后重试";
                }
            }

            internal void UpdateOptions(bool force)
            {
                var options=Hub.Reminders;
                if(!force && shown==options)return;
                shown=options;
                Set(switches[0],options.Waiting);
                Set(switches[1],options.Completion);
                Set(switches[2],options.LowQuota);
                Set(switches[3],options.PhoneFirst);
                board.observed.ForeColor=Dim;
                board.observed.Text="更改后自动保存到此电脑";

                static void Set(CheckBox toggle,bool enabled)
                {
                    toggle.Checked=enabled;
                    toggle.Text=enabled?"已开启":"已关闭";
                    toggle.ForeColor=enabled?Jade:Dim;
                    toggle.BackColor=enabled?Mint:Quiet;
                }
            }

            private Rectangle Box(int x,int y,int w,int h)=>new(
                (int)Math.Round(x*Width/727d),(int)Math.Round(y*Height/390d),
                (int)Math.Round(w*Width/727d),(int)Math.Round(h*Height/390d));

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g=e.Graphics;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                Round(g,new Rectangle(0,0,Width-1,Height-1),Math.Max(1,12*Width/727),Color.White,Divider);
                using var pen=new Pen(Divider);
                const TextFormatFlags flags=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
                    TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
                for(int i=0;i<Rows.Length;i++)
                {
                    int y=78*i;
                    if(i>0)
                    {
                        var line=Box(20,y,686,1);
                        g.DrawLine(pen,line.Left,line.Top,line.Right,line.Top);
                    }
                    TextRenderer.DrawText(g,Rows[i].Title,board.title,Box(20,y+10,565,30),Ink,flags);
                    TextRenderer.DrawText(g,Rows[i].Hint,board.normal,Box(20,y+40,565,26),Dim,flags);
                }
                TextRenderer.DrawText(g,"静默",board.normal,Box(604,332,102,38),Dim,flags|TextFormatFlags.HorizontalCenter);
            }
        }
    }
}
