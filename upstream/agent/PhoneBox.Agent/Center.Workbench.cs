using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using AnbyHub;

namespace PhoneBox.Agent;

internal sealed partial class Center
{
    // The desktop is a subscriber, never a second source of tasks or quotas.
    // All controls belong to the existing form and are disposed with it.
    private sealed partial class WorkbenchPage : Panel
    {
        private static readonly Color Divider=Color.FromArgb(219,232,228), Quiet=Color.FromArgb(232,241,238),
            Amber=Color.FromArgb(135,77,9), Sand=Color.FromArgb(255,243,220),
            Red=Color.FromArgb(148,48,39), Blush=Color.FromArgb(255,233,227);
        private readonly Label connection, status, hint, info, observed, sync, policy;
        private readonly Button overview, recent, settings, clock, more, clear;
        private readonly Panel banner;
        private ListView? history;
        private ReminderPanel? reminders;
        private readonly ProviderCard codex, gravity;
        private readonly Font normal, small, title, number;
        private enum Page { Overview, History, Reminders }
        private Page page;
        private Page? displayed;
        private bool active, subscribed, fast, expanded, relative;
        private string? lastPhone;
        private long lastRevision=-1, lastCheck=-1;
        private bool lastExpanded;
        private long clearUntil;
        private AiEvent[]? previous;

        internal WorkbenchPage(Center center)
        {
            SuspendLayout();
            DoubleBuffered=true;
            BackColor=Paper;
            normal=center.Face(10);
            small=center.Face(9);
            title=center.Face(12,true);
            number=center.Face(13,true);
            Line(this,24,15,390,40,"AI 工作台",center.Face(17,true),Ink);
            connection=Line(this,423,21,329,32,"",normal,Jade);
            connection.TextAlign=ContentAlignment.MiddleRight;
            var divider=Line(this,25,94,727,1,"",small,Dim);
            divider.BackColor=Divider;
            overview=ActionButton(this,25,57,78,35,normal,Overview);
            overview.Text="概览";
            recent=ActionButton(this,108,57,104,35,normal,()=>SelectPage(Page.History));
            recent.Text="最近动态";
            settings=ActionButton(this,217,57,104,35,normal,()=>SelectPage(Page.Reminders));
            settings.Text="提醒设置";
            clock=ActionButton(this,630,57,122,31,small,()=>{relative=!relative;RefreshPage();});
            clear=ActionButton(this,630,57,122,31,small,ClearHistory);
            banner=new Panel{Bounds=new Rectangle(25,108,727,65)};
            Controls.Add(banner);
            status=Line(banner,16,7,578,26,"",center.Face(11,true),Jade);
            hint=Line(banner,16,33,578,25,"",small,Dim);
            info=Line(banner,16,61,691,39,"",small,Ink);
            more=ActionButton(banner,605,15,104,35,small,()=>{expanded=!expanded;RefreshPage();});
            more.BackColor=Color.White;
            more.ForeColor=Ink;
            codex=new ProviderCard(this,"codex",25);
            gravity=new ProviderCard(this,"antigravity",397);
            observed=Line(this,25,505,350,28,"",small,Dim);
            sync=Line(this,376,505,376,28,"",small,Dim);
            sync.TextAlign=ContentAlignment.MiddleRight;
            policy=Line(this,26,102,724,34,"",small,Dim);
            ResumeLayout();
        }

        private ListView CreateHistory()
        {
            var list=new ListView
            {
                Bounds=new Rectangle(banner.Left,ScaleY(143),banner.Width,ScaleY(354)),
                View=View.Details,HeaderStyle=ColumnHeaderStyle.Nonclickable,
                FullRowSelect=true,MultiSelect=false,HideSelection=false,BorderStyle=BorderStyle.None,
                Font=normal,BackColor=Color.White,ForeColor=Ink,AccessibleName="工作台最近动态"
            };
            list.Columns.Add("时间",list.Width/4);
            list.Columns.Add("应用",list.Width/4);
            list.Columns.Add("状态变化",list.Width/2-SystemInformation.VerticalScrollBarWidth-4);
            list.Resize+=(_,_)=>{
                int width=list.ClientSize.Width;
                list.Columns[0].Width=width/4;
                list.Columns[1].Width=width/4;
                list.Columns[2].Width=Math.Max(1,width/2-SystemInformation.VerticalScrollBarWidth-4);
            };
            Controls.Add(list);
            return list;
        }

        internal void Overview()
        {
            expanded=false;
            SelectPage(Page.Overview);
        }

        private void SelectPage(Page next)
        {
            page=next;
            clearUntil=0;
            RefreshPage();
        }

        internal void ActivateView(bool visible)
        {
            active=visible;
            if(!visible)clearUntil=0;
            // Editing preferences must not keep the AI collectors alive on its own.
            bool subscribe=visible && page!=Page.Reminders;
            bool detail=subscribe && page==Page.Overview && expanded;
            if(subscribed!=subscribe || fast!=detail)
            {
                subscribed=subscribe;
                fast=detail;
                Workbench.Desktop(subscribed,fast);
            }
            if(visible)Render();
        }

        private void RefreshPage()=>ActivateView(active);

        private void ClearHistory()
        {
            if(clearUntil>Environment.TickCount64)
            {
                Workbench.ClearHistory();
                clearUntil=0;
            }
            else clearUntil=Environment.TickCount64+5000;
            RefreshPage();
        }

        private static string Provider(string id)=>id switch
        {
            "codex"=>"Codex","antigravity"=>"Antigravity",_=>"应用"
        };

        private static string Caption(string state)=>state switch
        {
            "waiting"=>"待确认","running"=>"执行中","idle"=>"空闲","offline"=>"未运行",
            "completed"=>"已完成","ended"=>"已结束","failed"=>"已失败","interrupted"=>"已中断",
            "quotaTimeout"=>"额度查询超时","quotaError"=>"额度查询失败","quotaRecovered"=>"额度查询已恢复",
            _=>"待核实"
        };

        private static string Quota(string state)=>state switch
        {
            "ok"=>"额度更新","cached"=>"上次缓存","loading"=>"正在刷新额度",
            "timeout"=>"额度查询超时","error"=>"额度查询失败","offline"=>"应用未运行",_=>"等待额度数据"
        };

        private static string Time(long stamp)
        {
            if(stamp<=0)return "—";
            var when=DateTimeOffset.FromUnixTimeMilliseconds(stamp).LocalDateTime;
            return when.ToString(when.Date==DateTime.Today?"HH:mm:ss":"MM-dd HH:mm:ss");
        }

        private static string TaskText(AiService s)
        {
            string counts=s.Waiting>0?$"{s.Waiting} 项待确认":"";
            if(s.Active>0)counts+=(counts.Length>0?" · ":"")+$"{s.Active} 项运行中";
            if(s.State=="unknown")return "任务状态暂不可读";
            if(s.State=="offline")return "等待应用启动";
            if(counts.Length==0)counts=s.State=="idle"?"暂无进行中的任务":"最近任务"+Caption(s.State);
            if(s.Since<=0)return counts;
            string prefix=s.State is "running" or "waiting" or "idle"?"首次检测 ":"";
            return $"{counts}  ·  {prefix}{Time(s.Since)}";
        }

        private static (string Title,string Hint,Color Fore,Color Back) Summary(AiBoard data)
        {
            var items=data.Services;
            if(data.CheckedAt==0 || items.Length==0)return ("正在读取任务状态","首次查询可能需要一点时间",Jade,Mint);
            var waiting=items.Where(s=>s.Waiting>0).ToArray();
            if(waiting.Length>0)
            {
                var apps=string.Join("、",waiting.Select(s=>Provider(s.Id)));
                return ($"{apps} 有 {waiting.Sum(s=>s.Waiting)} 项等待确认","请在电脑原应用中核对并处理，确认后自动更新",Amber,Sand);
            }
            var failure=items.FirstOrDefault(s=>s.State is "failed" or "interrupted");
            if(failure!=null)return ($"{Provider(failure.Id)} 最近任务{Caption(failure.State)}","请在原应用中查看原因",Red,Blush);
            var error=items.FirstOrDefault(s=>s.QuotaState is "timeout" or "error");
            if(error!=null)return ($"{Provider(error.Id)} {Quota(error.QuotaState)}",error.Captured>0
                ?"仅显示最近有效额度，稍后自动重试":"暂时没有可用额度，稍后自动重试",Amber,Sand);
            if(items.Any(s=>s.State=="unknown"))return ("部分任务状态待核实","读取恢复后自动更新",Amber,Sand);
            int activeCount=items.Sum(s=>s.Active);
            if(activeCount>0)return ($"正在执行 {activeCount} 项任务","暂时没有需要你处理的事项",Jade,Mint);
            if(items.All(s=>s.State=="offline"))return ("等待应用启动","打开 Codex 或 Antigravity 后自动读取任务和额度",Dim,Quiet);
            return ("当前没有进行中的任务","可在最近动态查看本次运行中的状态变化",Jade,Mint);
        }

        private static string Details(AiService s)
        {
            string time=Time(s.Since);
            string action=s.State switch
            {
                "waiting"=>$"{time} 首次检测到当前等待状态，请在原应用处理 {s.Waiting} 项确认",
                "failed" or "interrupted"=>$"{time} 任务{Caption(s.State)}，请回原应用核对原因",
                "ended" or "completed"=>$"{time} 任务{Caption(s.State)}，请回原应用查看结果",
                "offline"=>"未检测到应用进程，启动后自动恢复任务监测",
                "unknown"=>"正在核实任务状态，稍后自动重试",
                _=>TaskText(s)+"  ·  "+(s.Captured>0?"最近有效额度 "+Time(s.Captured):Quota(s.QuotaState))
            };
            return $"{Provider(s.Id)}  ·  {action}";
        }

        private static void SelectButton(Button b,bool selected)
        {
            b.ForeColor=selected?Jade:Dim;
            b.BackColor=selected?Mint:Paper;
        }

        private void Render()
        {
            var phone=Hub.Phone;
            bool changed=displayed!=page;
            if(changed || phone!=lastPhone)
            {
                lastPhone=phone;
                bool usb=phone.StartsWith("USB",StringComparison.Ordinal);
                connection.Text="A96   ·   "+phone;
                connection.ForeColor=usb || phone.StartsWith("Wi-Fi",StringComparison.Ordinal)?Jade:Dim;
                sync.Text=page switch
                {
                    Page.Reminders=>"需要确认时，请回电脑原应用处理",
                    Page.History=>"动态仅保存在本次运行的内存中",
                    _=>phone.EndsWith("AI 工作台",StringComparison.Ordinal)?"电脑与 A96 共用数据":
                        usb?"A96 从「控制」进入 AI 工作台":"电脑独立监测中"
                };
            }
            if(changed)
            {
                displayed=page;
                SelectButton(overview,page==Page.Overview);
                SelectButton(recent,page==Page.History);
                SelectButton(settings,page==Page.Reminders);
                banner.Visible=codex.Visible=gravity.Visible=clock.Visible=page==Page.Overview;
                clear.Visible=policy.Visible=page==Page.History;
                if(page==Page.History)history??=CreateHistory();
                if(history!=null)history.Visible=page==Page.History;
                if(page==Page.Reminders)reminders??=new ReminderPanel(this);
                if(reminders!=null)reminders.Visible=page==Page.Reminders;
            }
            if(page==Page.Reminders)
            {
                reminders!.UpdateOptions(changed);
                return;
            }
            var data=Workbench.Snapshot;
            if(changed || lastCheck!=data.CheckedAt)
            {
                lastCheck=data.CheckedAt;
                observed.ForeColor=Dim;
                observed.Text=lastCheck>0?"任务更新于 "+Time(lastCheck):"等待任务数据";
            }
            if(page==Page.History)
            {
                RenderHistory(history!,data.History);
                return;
            }
            clock.Text=relative?"显示重置时刻":"显示倒计时";
            if(changed || lastRevision!=data.Revision || lastExpanded!=expanded)
            {
                lastRevision=data.Revision;
                lastExpanded=expanded;
                more.Text=expanded?"收起详情":"查看详情";
                var alert=Summary(data);
                banner.BackColor=alert.Back;
                status.Text=alert.Title;
                hint.Text=alert.Hint;
                status.ForeColor=hint.ForeColor=alert.Fore;
                info.Visible=expanded;
                if(expanded)info.Text=string.Join(Environment.NewLine,data.Services.Select(Details));
            }
            int extra=expanded?info.Height+ScaleY(5):0;
            banner.Height=ScaleY(65)+extra;
            long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            codex.UpdateCard(data,ScaleY(188)+extra,ScaleY(498),now);
            gravity.UpdateCard(data,ScaleY(188)+extra,ScaleY(498),now);
        }

        private int ScaleY(int units)=>(int)Math.Round(units*Height/548d);

        private void RenderHistory(ListView history,AiEvent[] events)
        {
            clear.Text=clearUntil>Environment.TickCount64?"确认清空":"清空动态";
            if(previous==events)return;
            policy.Text=events.Length==0?"暂时没有新变化。首次读取的状态不计入动态。":
                $"本次运行  ·  {events.Length} 条变化  ·  最多保留最近 24 小时的 20 条";
            clear.Enabled=events.Length>0;
            previous=events;
            history.BeginUpdate();
            try
            {
                history.Items.Clear();
                foreach(var item in events.OrderByDescending(e=>e.At))
                    history.Items.Add(new ListViewItem(new[]{Time(item.At),Provider(item.Id),Caption(item.State)}));
            }
            finally{history.EndUpdate();}
        }

        private static void Round(Graphics g,Rectangle r,int radius,Color fill,Color? stroke=null)
        {
            if(r.Width<=0 || r.Height<=0)return;
            int d=Math.Max(1,Math.Min(radius*2,Math.Min(r.Width,r.Height)));
            using var path=new GraphicsPath();
            path.AddArc(r.Left,r.Top,d,d,180,90);
            path.AddArc(r.Right-d,r.Top,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
            path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            path.CloseFigure();
            using var brush=new SolidBrush(fill);
            g.FillPath(brush,path);
            if(stroke is { } line)
            {
                using var pen=new Pen(line);
                g.DrawPath(pen,path);
            }
        }

        // Only the group selectors need child windows. Draw the non-interactive
        // text and bars together, invalidating on a snapshot or clock change.
        private sealed class ProviderCard : Panel
        {
            private sealed record GroupPage(string Name,AiLimit[] Limits);
            private readonly WorkbenchPage board;
            private readonly string id;
            private readonly Button first,second;
            private GroupPage[] groups=[];
            private int selected;
            private long revision=-1, drawnAt;
            private bool relative;
            private AiService? service;
            private GroupPage? Selected=>groups.Length==0?null:groups[selected];

            internal ProviderCard(WorkbenchPage owner,string source,int left)
            {
                board=owner;
                id=source;
                Bounds=new Rectangle(left,188,355,310);
                DoubleBuffered=true;
                ResizeRedraw=true;
                AccessibleRole=AccessibleRole.Grouping;
                AccessibleName=Provider(id);
                BackColor=Paper;
                first=ActionButton(this,111,89,111,28,owner.small,()=>Choose(0));
                second=ActionButton(this,224,89,113,28,owner.small,()=>Choose(1));
                first.UseMnemonic=second.UseMnemonic=false;
                owner.Controls.Add(this);
            }

            private static string GroupName(string group)=>group switch
            {
                "codex"=>"Codex","gemini"=>"Gemini","claude"=>"Claude & GPT",_=>"其他额度"
            };

            private static GroupPage[] Pages(AiLimit[] limits)
            {
                return limits.GroupBy(q=>q.Group)
                    .OrderBy(g=>g.Key switch {"codex" or "gemini"=>0,"claude"=>1,_=>2})
                    .SelectMany(g=>g.OrderBy(q=>q.Period switch {"5h"=>0,"week"=>1,_=>2}).Chunk(2)
                        .Select((items,index)=>new GroupPage(GroupName(g.Key)+(index==0?"":" "+(index+1)),items))).ToArray();
            }

            private void Choose(int index)
            {
                if(groups.Length<2)return;
                selected=groups.Length==2?index:(selected+1)%groups.Length;
                drawnAt=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                UpdateSelection();
                Invalidate();
            }

            private void UpdateSelection()
            {
                first.Visible=groups.Length==2;
                second.Visible=groups.Length>=2;
                if(groups.Length==2)
                {
                    first.Text=groups[0].Name;
                    second.Text=groups[1].Name;
                    SelectButton(first,selected==0);
                    SelectButton(second,selected==1);
                }
                if(groups.Length>2)
                {
                    second.Text=$"下一组  {selected+1}/{groups.Length}";
                    SelectButton(second,true);
                }
            }

            internal void UpdateCard(AiBoard data,int top,int bottom,long now)
            {
                if(Top!=top || Height!=bottom-top)SetBounds(Left,top,Width,bottom-top);
                bool changed=drawnAt==0;
                if(revision!=data.Revision || changed)
                {
                    revision=data.Revision;
                    var next=data.Services.FirstOrDefault(s=>s.Id==id);
                    if(changed || service?.Limits!=next?.Limits)
                    {
                        var before=Selected?.Name;
                        groups=next==null?[]:Pages(next.Limits);
                        selected=Math.Max(0,Array.FindIndex(groups,g=>g.Name==before));
                        UpdateSelection();
                    }
                    changed|=service!=next;
                    service=next;
                }
                if(!changed && relative==board.relative && drawnAt/60000==now/60000 && !HasExpired(now))return;
                relative=board.relative;
                drawnAt=now;
                Invalidate();
            }

            private bool HasExpired(long now)
            {
                if(Selected is { } group)
                    foreach(var q in group.Limits)if(q.Reset>drawnAt && q.Reset<=now)return true;
                return false;
            }

            private int Px(int value)=>(int)Math.Round(value*Width/355d);
            private Rectangle Box(int x,int y,int w,int h)=>new(Px(x),Px(y),Px(w),Px(h));

            private void TextAt(Graphics g,string text,Font font,Color color,int x,int y,int w,int h,
                TextFormatFlags align=TextFormatFlags.Left)
            {
                TextRenderer.DrawText(g,text,font,Box(x,y,w,h),color,align|TextFormatFlags.SingleLine|
                    TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
            }

            private void DrawBrand(Graphics g)
            {
                bool isCodex=id=="codex";
                Round(g,Box(18,15,35,35),Px(10),isCodex?Mint:Color.FromArgb(237,240,255));
                using var pen=new Pen(isCodex?Jade:Color.FromArgb(73,88,190),1.7f*Width/355f)
                    {StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                Point P(int x,int y)=>new(Px(x),Px(y));
                if(isCodex)
                {
                    g.DrawLines(pen,new[]{P(28,27),P(34,33),P(28,39)});
                    g.DrawLine(pen,P(36,39),P(43,39));
                }
                else
                {
                    g.DrawBeziers(pen,new[]{P(26,38),P(31,37),P(32,26),P(35,26),P(39,26),P(39,37),P(45,38)});
                    g.DrawLines(pen,new[]{P(31,35),P(35,33),P(40,35)});
                }
            }

            private string ResetTime(long stamp)
            {
                if(stamp<=0)return "重置时间未知";
                if(stamp<=drawnAt)return "等待刷新";
                if(relative)
                {
                    long minutes=(stamp-drawnAt+59999)/60000;
                    if(minutes<60)return $"{minutes} 分钟后重置";
                    if(minutes<1440)return $"{minutes/60} 时 {minutes%60} 分后重置";
                    return $"{minutes/1440} 天 {minutes/60%24} 时后重置";
                }
                var time=DateTimeOffset.FromUnixTimeMilliseconds(stamp).LocalDateTime;
                return time.ToString(time.Date==DateTime.Today?"今天 HH:mm 重置":"MM-dd HH:mm 重置");
            }

            private string DrawLimit(Graphics g,AiLimit q,int y,bool cached)
            {
                var name=q.Period switch {"5h"=>"5 小时","week"=>"周额度",_=>"其他额度"};
                bool expired=q.Reset>0 && drawnAt>=q.Reset;
                var percent=expired?null:q.Percent;
                var reset=ResetTime(q.Reset);
                string value=expired?"—":percent.HasValue?$"{percent:0.#}%":q.Amount?.ToString("0.##")??"—";
                TextAt(g,name,board.normal,Ink,18,y,68,26);
                TextAt(g,reset,board.small,Dim,87,y,158,26);
                TextAt(g,value,board.number,cached?Dim:percent<20?Amber:Ink,239,y,98,26,TextFormatFlags.Right);
                if(percent.HasValue)
                {
                    Round(g,Box(18,y+31,319,7),Px(4),Quiet);
                    int length=(int)Math.Round(319*Math.Clamp(percent.Value,0,100)/100);
                    Round(g,Box(18,y+31,length,7),Px(4),cached?Dim:percent<20?Color.FromArgb(231,160,53):Color.FromArgb(0,171,130));
                }
                return $"{name} {value}，{reset}";
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g=e.Graphics;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                Round(g,new Rectangle(0,0,Width-1,Height-1),Px(12),Color.White,Divider);
                DrawBrand(g);
                TextAt(g,Provider(id),board.title,Ink,63,15,177,35);
                var state=service?.State??"unknown";
                var (fore,back)=state switch
                {
                    "waiting"=>(Amber,Sand),
                    "failed" or "interrupted"=>(Red,Blush),
                    "offline" or "idle" or "unknown"=>(Dim,Quiet),
                    _=>(Jade,Mint)
                };
                Round(g,Box(258,19,79,27),Px(14),back);
                TextAt(g,Caption(state),board.small,fore,258,19,79,27,TextFormatFlags.HorizontalCenter);
                string task=service==null?"等待任务状态":TaskText(service);
                TextAt(g,task,board.small,Dim,18,53,319,23);
                using(var pen=new Pen(Divider))g.DrawLine(pen,Px(18),Px(81),Px(337),Px(81));
                bool named=groups.Length>2 || groups.Length==1 && Selected?.Name!="Codex";
                string heading=named?"剩余额度  ·  "+Selected?.Name:"剩余额度";
                TextAt(g,heading,board.small,Dim,18,89,named?191:102,28);
                string quotaState=service?.QuotaState??"unknown";
                bool cached=quotaState!="ok";
                string label=Quota(quotaState);
                if(service is {Captured:>0} s)label+=(cached && quotaState!="cached"?"  ·  缓存于 ":"于 ")+Time(s.Captured);
                var accessibility=$"{Caption(state)}，{task}。{heading}。";
                int h=(int)Math.Round(355d*Height/Width);
                if(Selected is { } group)
                {
                    int spacing=(h-160)/2;
                    for(int i=0;i<group.Limits.Length;i++)
                        accessibility+=DrawLimit(g,group.Limits[i],124+(spacing-38)/2+i*spacing,cached)+"。";
                }
                else
                {
                    TextAt(g,"—",board.number,Dim,18,133,319,31);
                    TextAt(g,quotaState=="loading"?"正在读取额度":"暂无可用额度",board.small,Dim,18,166,319,26);
                }
                TextAt(g,label,board.small,cached?Amber:Dim,18,h-38,319,26);
                AccessibleDescription=accessibility+label;
            }
        }
    }
}
