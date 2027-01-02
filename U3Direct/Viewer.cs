// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

namespace Direct {
internal sealed class TraceCanvas : Control {
    readonly float scale;
    readonly Color muted=Color.FromArgb(156,184,201), grid=Color.FromArgb(43,67,84);
    readonly Color[] colors={Color.FromArgb(76,225,204),Color.FromArgb(255,182,93),Color.FromArgb(127,191,255),Color.FromArgb(211,171,255)};
    readonly WaveData data;
    readonly List<int> lanes=new List<int>();
    int reference,other,dragX,dragStart;
    bool moving;
    public int Start,Span,A,B;
    internal Measurement Selected {get;private set;}
    internal bool KeepCursors;
    internal void SetMeasurement(Measurement window) {
        Selected=window;
        Invalidate();
    }
    public void ShowMeasurement() {
        if (Selected==null || Selected.Count==0) return;
        Window(Selected.First,Selected.Count);
    }
    public int ManualTrigger {get;private set;}
    public int Zero {get {return ManualTrigger>=0?ManualTrigger:Math.Max(0,data.Trigger);}}
    public void UseA() {ManualTrigger=A;RefreshView();}
    public void RestoreZero() {ManualTrigger=-1;RefreshView();}
    public event Action ChangedView;
    int Px(int n) { return (int)Math.Round(scale*n); }
    int Axis {get {return Math.Min(Width/3,Px(231));}}
    int PlotWidth {get {return Math.Max(1,Width-Axis-Px(12));}}
    public TraceCanvas(WaveData wave,float dpi) {
        data=wave;scale=dpi;Dock=DockStyle.Fill;ManualTrigger=-1;
        BackColor=Color.FromArgb(14,30,44);DoubleBuffered=true;ResizeRedraw=true;
        SetStyle(ControlStyles.Selectable,true); TabStop=true;
        Cursor=Cursors.Cross;
        SelectLanes(0,1,false);ResetView();
    }
    public void SelectLanes(int a,int b,bool active) {
        reference=a;other=b;lanes.Clear();
        for(int c=0;c<16;c++) if (!active || data.Signals[c].Edges>0 || c==a || c==b || c==data.TriggerChannel) lanes.Add(c);
        Invalidate();
    }
    void RefreshView() {Invalidate(); if (ChangedView!=null) ChangedView();}
    public void Window(int start,int width) {
        Span=Math.Max(Math.Min(data.Count,8),Math.Min(data.Count,width));
        Start=Math.Max(0,Math.Min(data.Count-Span,start));RefreshView();
    }
    public void ResetView() {
        int span=data.DefaultSpan;
        int anchor=ManualTrigger>=0 || data.Trigger>=0?Zero:data.Count/2;
        Window(anchor-span/2,span); if(!KeepCursors) ResetCursors();
    }
    public void ResetCursors() {A=Start+Span/3;B=Start+2*Span/3;RefreshView();}
    public void Zoom(double factor,double frac) {
        frac=Math.Max(0,Math.Min(1,frac));
        int width=Math.Max(Math.Min(8,data.Count),Math.Min(data.Count,(int)Math.Round(Span*factor)));
        Window(Start+(int)Math.Round((Span-width)*frac),width);
    }
    public void ZoomAB() {
        if (A==B) return;
        int width=Math.Min(data.Count,Math.Max(8,(int)Math.Ceiling(1.2*(Math.Abs(A-B)+1))));
        Window((A+B-width)/2,width);
    }
    public int IndexAt(int x) {
        return Math.Min(data.Count-1,Math.Max(0,Start+(int)Math.Round((x-Axis)*(double)(Span-1)/PlotWidth)));
    }
    int X(int index) {return Axis+(int)Math.Round((index-Start)*(double)PlotWidth/(Span-1));}
    protected override void OnMouseWheel(MouseEventArgs e) {
        Zoom(e.Delta>0 ? 0.5 : 2,(e.X-Axis)/(double)PlotWidth);
        base.OnMouseWheel(e);
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);Focus();
        if (e.X<Axis) return;
        if (e.Y>Height-Px(27)) {
            int middle=(int)Math.Round((e.X-Axis)*(data.Count-1.0)/PlotWidth);
            Window(middle-Span/2,Span); return;
        }
        if (e.Button==MouseButtons.Right || (ModifierKeys&Keys.Shift)!=0) { B=IndexAt(e.X); RefreshView();return; }
        if (e.Button==MouseButtons.Left) {dragX=e.X; dragStart=Start;moving=false;Capture=true;}
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        if (Capture && e.Button==MouseButtons.Left) {
            if (Math.Abs(e.X-dragX)>Px(3)) moving=true;
            if (moving) Window(dragStart+(int)Math.Round((dragX-e.X)*(double)Span/PlotWidth),Span);
        }
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        if (Capture && e.Button==MouseButtons.Left) {
            Capture=false;
            if (!moving && e.X>=Axis && e.Y<Height-Px(27)) {A=IndexAt(e.X);RefreshView();}
        }
        base.OnMouseUp(e);
    }
    protected override bool IsInputKey(Keys k) {
        return k==Keys.Left || k==Keys.Right || base.IsInputKey(k);
    }
    protected override void OnKeyDown(KeyEventArgs e) {
        if(e.KeyCode==Keys.Left || e.KeyCode==Keys.Right)
            Window(Start+(e.KeyCode==Keys.Left?-1:1)*Math.Max(1,Span/5),Span);
        if(e.KeyCode==Keys.Home) ResetView();
        base.OnKeyDown(e);
    }
    void Caption(Graphics g,string text,int x,int y,int width,int h,Color color,bool center=false) {
        if(width<=0||h<=0) return;
        TextRenderer.DrawText(g,text,Font,new Rectangle(x,y,width,h),color,
            TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
            TextFormatFlags.EndEllipsis|(center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
    }
    void Marker(Graphics g,int index,string text,Color color,int top,int bottom,int band) {
        if(index<Start || index>=Start+Span) return;
        int x=X(index);
        using(var p=new Pen(color,Math.Max(1f,scale))) {
            if(text=="T" || text=="仮T") p.DashStyle=DashStyle.Dash;
            g.DrawLine(p,x,top,x,bottom);
        }
        int box=Px(text=="仮T"?34:21);
        int at=Math.Min(Width-box-1,Math.Max(Axis,x-box/2));
        using(var brush=new SolidBrush(color)) g.FillRectangle(brush,at,band,box,Px(19));
        Caption(g,text,at,band,box,Px(19),BackColor,true);
    }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        var g=e.Graphics;
        int top=Px(48),bottom=Height-Px(32),width=PlotWidth,left=Axis;
        if (bottom-top<lanes.Count*4 || width<20) return;
        int rows=lanes.Count;
        bool valid=Selected!=null && Selected.Count>0;
        bool partialRange=valid && Selected.Count<data.Count;
        using(var tint=new SolidBrush(Color.FromArgb(21,43,61)))
        using(var line=new Pen(grid)) {
            for(int j=0;j<rows;j++) {
                int c=lanes[j],y=top+j*(bottom-top)/rows,h=top+(j+1)*(bottom-top)/rows-y;
                if(c==reference || c==other) g.FillRectangle(tint,0,y,Width,h);
                g.DrawLine(line,0,y,left+width,y);
                var s=valid?Selected.Signals[c]:null;
                Color color=colors[c%4];
                string label=s==null?"—":s.Cycles>0?Units.Frequency(data.Hz/s.Period)+"   "+s.Duty.ToString("0.0")+"%":
                    s.Edges==0?((data.Values[Selected.First]&(1<<c))==0?"Low":"High"):s.Edges.ToString("N0")+" edges";
                Caption(g,"D"+c,Px(10),y,Px(40),h,color);
                Caption(g,label,Px(49),y,left-Px(52),h,muted);
            }
            Caption(g,"入力     周波数  /  Duty",Px(10),0,left-Px(13),Px(30),muted);
            Caption(g,"左 A  /  右 B   •   ホイールで拡縮",Px(10),Px(24),left-Px(13),Px(20),muted);
            int ticks=Math.Min(10,Math.Max(2,width/Px(120)));
            for (int j=0;j<=ticks;j++) {
                int i=Start+(int)Math.Round((Span-1)*j/(double)ticks),x=X(i);
                g.DrawLine(line,x,top,x,bottom);
                int tw=Math.Min(Px(137),width/ticks);
                int tx=Math.Min(Width-tw-Px(3),Math.Max(left-Px(30),x-tw/2));
                Caption(g,Units.Time(data.Seconds(i-Zero)),tx,0,tw,Px(25),muted,true);
            }
            g.DrawLine(line,left,bottom,left+width,bottom);
        }
        // Dim only the unused part of the plot background, never the traces.
        if (partialRange) {
            int x1=left+(int)((long)width*Math.Max(0,Math.Min(Span,Selected.First-Start))/Span);
            int x2=left+(int)((long)width*Math.Max(0,Math.Min(Span,Selected.Last+1-Start))/Span);
            using(var shade=new SolidBrush(Color.FromArgb(110,1,9,16))) {
                g.FillRectangle(shade,left,top,x1-left,bottom-top);
                g.FillRectangle(shade,x2,top,left+width-x2,bottom-top);
            }
            if(Selected.Last>=Start && Selected.First<Start+Span)
                using(var gold=new SolidBrush(Color.FromArgb(255,196,87)))
                    g.FillRectangle(gold,x1,top-Px(3),Math.Max(1,x2-x1),Px(3));
        }
        // Coalesce pixels containing multiple samples, retaining both levels.
        bool dense=Span>width+1;
        int steps=dense?width+1:Span;
        int[] xpos=new int[steps],words=new int[steps],switched=new int[steps];
        for(int k=0;k<steps;k++) {
            int first=Start+(dense?(int)((long)k*Span/steps):k);
            int last=dense?Start+(int)((long)(k+1)*Span/steps)-1:first;
            xpos[k]=dense?left+k:X(first);
            words[k]=data.Values[last];
            if (dense) switched[k]=data.Changed(k==0?first:first-1,last);
        }
        for(int j=0;j<rows;j++) {
            int c=lanes[j],bit=1<<c,y=top+j*(bottom-top)/rows,h=top+(j+1)*(bottom-top)/rows-y;
            int hi=y+Math.Max(2,h/5),lo=y+h-Math.Max(2,h/5);
            Color color=colors[c%4];
            using(var p=new Pen(color,Math.Max(1f,(dense?1f:1.7f)*scale))) {
                int level=(words[0]&bit)!=0?hi:lo,run=left;
                for(int k=0;k<steps;k++) {
                    int next=(words[k]&bit)!=0?hi:lo;
                    if (next!=level || (switched[k]&bit)!=0) {
                        if(run<xpos[k]) g.DrawLine(p,run,level,xpos[k],level);
                        g.DrawLine(p,xpos[k],hi,xpos[k],lo);
                        level=next;run=xpos[k];
                    }
                }
                if(run<left+width) g.DrawLine(p,run,level,left+width,level);
                if (!dense && width/steps>Px(7)) {
                    using(var dots=new SolidBrush(color)) {
                        int r=Px(2);
                        for(int k=0;k<steps;k++)
                            g.FillEllipse(dots,xpos[k]-r,((words[k]&bit)!=0?hi:lo)-r,2*r,2*r);
                    }
                }
            }
        }
        Marker(g,data.Trigger,"T",Color.FromArgb(251,145,136),top,bottom,Px(26));
        Marker(g,A,"A",Color.FromArgb(255,216,102),top,bottom,Px(26));
        Marker(g,B,"B",Color.FromArgb(165,194,255),top,bottom,Px(26));
        Marker(g,ManualTrigger,"仮T",Color.FromArgb(161,237,139),top,bottom,bottom-Px(19));
        int bar=bottom+Px(11);
        Caption(g,"記録全体   /   クリックで移動",Px(10),bottom,left-Px(14),Height-bottom,muted);
        using(var grey=new SolidBrush(grid)) g.FillRectangle(grey,left,bar,width,Px(10));
        int boxWidth=Math.Min(width,Math.Max(Px(5),(int)((long)Span*width/data.Count)));
        int offset=(int)((long)Start*(width-boxWidth)/Math.Max(1,data.Count-Span));
        using(var teal=new SolidBrush(colors[0])) g.FillRectangle(teal,left+offset,bar,boxWidth,Px(10));
        if(partialRange) {
            int x1=left+(int)((long)width*Selected.First/data.Count);
            int x2=left+(int)((long)width*(Selected.Last+1)/data.Count);
            using(var gold=new SolidBrush(Color.FromArgb(255,196,87)))
                g.FillRectangle(gold,x1,bar-Px(6),Math.Max(1,x2-x1),Px(4));
        }
        OverviewMark(g,data.Trigger,Color.FromArgb(251,145,136),bar);
        OverviewMark(g,ManualTrigger,Color.FromArgb(161,237,139),bar);
    }
    void OverviewMark(Graphics g,int index,Color color,int bar) {
        if (index<0) return;
        int x=Axis+(int)Math.Round(index*(double)PlotWidth/(data.Count-1));
        using (var pen=new Pen(color,Math.Max(2,Px(2)))) g.DrawLine(pen,x,bar-Px(4),x,bar+Px(14));
    }
}
internal sealed class Viewer : Form {
    readonly WaveData data;
    internal readonly TraceCanvas Plot;
    readonly ComboBox reference=new ComboBox(),other=new ComboBox();
    readonly CheckBox active=new CheckBox();
    readonly Label stats=new Label(),phase=new Label(),cursor=new Label();
    readonly Button resetView,restore;
    readonly Label origin=new Label(),bounds=new Label();
    readonly ComboBox scope=new ComboBox();
    readonly Button fitRange;
    int lastA=-1,lastB=-1,lastTrigger=-2;
    bool shown;
    internal MeasureScope Scope {
        get {return (MeasureScope)scope.SelectedIndex;}
        set {scope.SelectedIndex=(int)value;}
    }
    internal string BoundsText {get {return bounds.Text;}}
    internal string StatsText {get {return stats.Text;}}
    readonly float scale;
    readonly Color ink=Color.FromArgb(22,44,64),teal=Color.FromArgb(0,111,97);
    CancellationTokenSource pending;
    int Px(int n) {return (int)Math.Round(n*scale);}
    Button ActionButton(string name,Action run) {
        var b=new Button {AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Text=name,
            FlatStyle=FlatStyle.Flat,ForeColor=ink,BackColor=Color.White,Padding=new Padding(Px(6),Px(2),Px(6),Px(2)),
            Margin=new Padding(0,Px(3),Px(6),Px(3)),Cursor=Cursors.Hand};
        b.FlatAppearance.BorderColor=Color.FromArgb(184,202,213);
        b.Click+=delegate {run();Plot.Focus();};
        return b;
    }
    internal Viewer(WaveData wave) {
        data=wave;AutoScaleMode=AutoScaleMode.None;Font=new Font("Yu Gothic UI",10F);
        using(var g=CreateGraphics()) scale=g.DpiX/96f;
        Text="U3 Direct   /   波形   "+data.Name+"    •    "+Acquisition.Version;
        StartPosition=FormStartPosition.CenterScreen;ForeColor=ink;BackColor=Color.FromArgb(240,246,248);
        var screen=Screen.FromControl(this).WorkingArea;
        MinimumSize=new Size(Px(760),Px(560));
        ClientSize=new Size(Math.Min(Px(1320),screen.Width-Px(55)),Math.Min(Px(872),screen.Height-Px(72)));
        var panel=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Padding=new Padding(Px(12))};
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for(int i=0;i<7;i++) panel.RowStyles.Add(new RowStyle(i==2?SizeType.Percent:SizeType.AutoSize,i==2?100:0));
        Controls.Add(panel);
        string trigger=data.Trigger<0?"即時取得":("T  D"+data.TriggerChannel+
            (data.Mode=="rising"?" ↑":" ↓")+(data.RequestedPosition<0?"":"   設定 "+data.RequestedPosition+"%")+
            String.Format("   検出 {0:0.###}%",100.0*data.Trigger/data.Count));
        var title=new Label {Text=String.Format("  {0}    •    {1} MS/s    •    {2:N0} 点    •    {3}    •    {4:0.00} V    •    {5}",
            data.Name,data.Hz/1000000,data.Count,Units.Time(data.Seconds(data.Count)),data.Millivolts/1000.0,trigger),
            Font=new Font(Font,FontStyle.Bold),AutoSize=true,Dock=DockStyle.Fill,Padding=new Padding(Px(6)),BackColor=ink,ForeColor=Color.White};
        panel.Controls.Add(title,0,0);
        Plot=new TraceCanvas(data,scale) {Font=new Font("Yu Gothic UI",9F)};
        panel.Controls.Add(Plot,0,2);
        var tools=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,WrapContents=true};
        active.Text="変化あり＋選択ch";active.AutoSize=true;
        resetView=ActionButton("初期表示",Plot.ResetView);
        restore=ActionButton("仮T 解除",Plot.RestoreZero);
        origin.AutoSize=true;origin.ForeColor=teal;origin.Font=new Font(Font,FontStyle.Bold);
        tools.Controls.AddRange(new Control[]{ActionButton("＋ 拡大",()=>Plot.Zoom(.5,.5)),ActionButton("－ 縮小",()=>Plot.Zoom(2,.5)),
            ActionButton("全体",()=>Plot.Window(0,data.Count)),resetView,
            ActionButton("A–B 拡大",Plot.ZoomAB),ActionButton("A/B 戻す",Plot.ResetCursors),active,
            ActionButton("A を仮T に",Plot.UseA),restore,origin});
        foreach(Control c in tools.Controls) c.Anchor=AnchorStyles.Left;
        panel.Controls.Add(tools,0,1);
        foreach(var l in new[]{cursor,stats,phase}) {
            l.Dock=DockStyle.Fill;l.AutoSize=true;l.Padding=new Padding(Px(6),Px(3),Px(6),Px(3));
            l.BackColor=Color.White;
        }
        cursor.ForeColor=teal;cursor.Font=new Font(Font,FontStyle.Bold);
        panel.Controls.Add(cursor,0,3);
        var row=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,WrapContents=true};
        foreach(var combo in new[]{reference,other}) {
            combo.DropDownStyle=ComboBoxStyle.DropDownList;combo.Width=Px(80);
            for(int i=0;i<16;i++) combo.Items.Add("D"+i);
        }
        var live=new List<int>();
        for(int i=0;i<16;i++) if(data.Signals[i].Edges>0) live.Add(i);
        reference.SelectedIndex=live.Count>0?live[0]:0;other.SelectedIndex=live.Count>1?live[1]:reference.SelectedIndex==0?1:0;
        scope.DropDownStyle=ComboBoxStyle.DropDownList;
        scope.Width=Px(161);scope.AccessibleName="測定区間";
        scope.Items.AddRange(new object[]{"記録全体","トリガー前","トリガー以降","A–B 間","共通区間（自動）"});
        Scope=MeasureScope.Entire;
        fitRange=ActionButton("区間を表示",Plot.ShowMeasurement);
        fitRange.Enabled=false;
        bounds.AutoSize=true;bounds.ForeColor=teal;
        row.Controls.AddRange(new Control[]{new Label {AutoSize=true,Text="基準"},reference,new Label {AutoSize=true,Text="比較"},other,
            new Label {AutoSize=true,Text="   測定区間",Font=new Font(Font,FontStyle.Bold)},scope,fitRange,bounds});
        foreach(Control c in row.Controls) c.Anchor=AnchorStyles.Left;
        panel.Controls.Add(row,0,4);panel.Controls.Add(stats,0,5);panel.Controls.Add(phase,0,6);
        reference.SelectedIndexChanged+=UpdatePair;other.SelectedIndexChanged+=UpdatePair;
        scope.SelectedIndexChanged+=UpdatePair;
        active.CheckedChanged+=delegate {Plot.SelectLanes(reference.SelectedIndex,other.SelectedIndex,active.Checked);};
        Plot.ChangedView+=UpdateCursors;
        Shown+=delegate {shown=true;UpdatePair(null,null);Plot.Focus();};
        FormClosing+=delegate {shown=false;if (pending!=null) pending.Cancel();};
        UpdateCursors();
    }
    internal bool ActiveOnly {set {active.Checked=value;}}
    internal void Pair(int a,int b) {reference.SelectedIndex=a;other.SelectedIndex=b;}
    internal string PhaseText {get {return phase.Text;}}
    int Trigger {get {return Plot.ManualTrigger>=0?Plot.ManualTrigger:data.Trigger;}}
    void ShowBounds() {
        var m=Plot.Selected;
        if(m==null || m.Count==0) return;
        int zero=Plot.Zero;
        bounds.Text=String.Format("{0} ～ {1}    {2:N0} 点",Units.Time(data.Seconds(m.First-zero)),
            Units.Time(data.Seconds(m.Last-zero)),m.Count);
    }
    void UpdateCursors() {
        int zero=Plot.Zero;
        bool manual=Plot.ManualTrigger>=0;
        resetView.Text=manual?"仮T 中心":data.Trigger>=0?"T 中心":"初期表示";
        restore.Enabled=manual;
        origin.Text=manual?String.Format("0 s ＝ 仮T  （{0:0.###}%）",100.0*zero/data.Count):
            (data.Trigger>=0?"0 s ＝ T":"0 s ＝ 先頭");
        double delta=data.Seconds(Plot.B-Plot.A);
        cursor.Text=String.Format("A   {0}   [0x{1:X4}]      B   {2}   [0x{3:X4}]      B − A   {4}      1/|Δt|   {5}      表示 {6:N0} 点",
            Units.Time(data.Seconds(Plot.A-zero)),data.Values[Plot.A],Units.Time(data.Seconds(Plot.B-zero)),data.Values[Plot.B],
            Units.Time(delta),delta==0?"—":Units.Frequency(1/Math.Abs(delta)),Plot.Span);
        bool moved=lastA!=Plot.A || lastB!=Plot.B;
        bool triggerChanged=lastTrigger!=Trigger;
        lastA=Plot.A;lastB=Plot.B;lastTrigger=Trigger;
        if ((Scope==MeasureScope.Between && moved) ||
            ((Scope==MeasureScope.Before || Scope==MeasureScope.After) && triggerChanged))
            UpdatePair(null,null);
        else if(triggerChanged) ShowBounds();
    }
    string Readout(Measurement m,int c) {
        var s=m.Signals[c];
        if(s.Edges==0) return "D"+c+"    "+((data.Values[m.First]&(1<<c))==0?"Low":"High")+"    変化 0";
        return "D"+c+"    "+(s.Cycles==0?"完全な周期なし":Units.Frequency(data.Hz/s.Period)+"    周期 "+Units.Time(data.Seconds(s.Period))+
            "    Duty "+s.Duty.ToString("0.00")+"%    High "+Units.Time(data.Seconds(s.High)))+"    変化 "+s.Edges.ToString("N0");
    }
    string Delay(Phase p,double samples) {
        return Units.Time(data.Seconds(samples))+"  ("+p.Degrees(samples).ToString("0.00")+"°)";
    }
    void Present(Measurement result,int a,int b) {
        Plot.SetMeasurement(result);
        fitRange.Enabled=result.Count>0;
        if(result.Error!=null) {
            bounds.Text=result.Error;
            stats.Text="D"+a+"    —"+Environment.NewLine+"D"+b+"    —";
            phase.Text="位相差  —";
            return;
        }
        ShowBounds();
        stats.Text=Readout(result,a)+Environment.NewLine+Readout(result,b);
        var p=result.Phase;
        if(p!=null) {
            phase.Text=String.Format("D{0} → D{1}（＋は遅れ）    立上り {2}    立下り {3}    High 中心 {4}    {5:N0} 組",
                a,b,Delay(p,p.Rise),Delay(p,p.Fall),Delay(p,p.Center),p.Pairs);
        } else {
            var x=result.Signals[a];var y=result.Signals[b];
            string message=a==b?"異なる 2 ch を選んでください。":
                x.Cycles<1 || y.Cycles<1?"区間内で両方の ch に 2 回以上の立ち上がりが必要です。":
                Math.Abs(x.Cycles-y.Cycles)>1 && Scope==MeasureScope.Entire?"周期数が異なります。「共通区間（自動）」をお試しください。":
                "区間内で対応する安定したパルスを確認できません。";
            phase.Text="位相差  —   "+message;
        }
    }
    async void UpdatePair(object sender,EventArgs e) {
        int a=reference.SelectedIndex,b=other.SelectedIndex;
        if (!shown || a<0 || b<0 || scope.SelectedIndex<0 || IsDisposed || Disposing) return;
        var mode=Scope;
        int trigger=Trigger,left=Plot.A,right=Plot.B;
        Plot.KeepCursors=mode==MeasureScope.Between;
        Plot.SelectLanes(a,b,active.Checked);
        if (pending!=null) pending.Cancel();
        var source=new CancellationTokenSource();pending=source;
        try {
            Measurement result;
            if(data.Count<=65536 || (mode==MeasureScope.Between && Math.Abs(right-left)<65536)) {
                result=data.Analyze(mode,trigger,left,right,a,b,source.Token);
            } else {
                Plot.SetMeasurement(null);fitRange.Enabled=false;
                bounds.Text="測定中…";phase.Text="位相差  —";stats.Text="—"+Environment.NewLine+"—";
                result=await Task.Run(()=>data.Analyze(mode,trigger,left,right,a,b,source.Token));
            }
            if (pending==source && shown && !IsDisposed && !Disposing && !source.IsCancellationRequested)
                Present(result,a,b);
        } catch(OperationCanceledException) {}
          catch(Exception ex) {
            if (pending==source && shown && !IsDisposed && !Disposing && !source.IsCancellationRequested)
                Present(new Measurement("測定エラー  "+ex.Message),a,b);
          }
        finally {if (pending==source) pending=null;source.Dispose();}
    }
}
}
