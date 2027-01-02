// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows.Forms;
using System.Globalization;
using System.Collections.Generic;

[assembly:System.Reflection.AssemblyTitle("U3 Direct")]
[assembly:System.Reflection.AssemblyVersion("0.2.2.0")]

namespace Direct {
internal sealed class MainWindow : Form {
    readonly Color ink=Color.FromArgb(23,42,67),green=Color.FromArgb(0,111,93),red=Color.FromArgb(173,46,32);
    readonly ComboBox rate=new ComboBox(),count=new ComboBox();
    readonly ComboBox triggerMode=new ComboBox(),triggerChannel=new ComboBox();
    readonly NumericUpDown position=new NumericUpDown();
    readonly TrackBar positionBar=new TrackBar();
    readonly Button midpoint=new Button();
    readonly Label durations=new Label();
    readonly NumericUpDown repeats=new NumericUpDown();
    readonly CheckBox showWave=new CheckBox();
    readonly NumericUpDown threshold=new NumericUpDown();
    readonly TextBox resource=new TextBox(),folder=new TextBox(),journal=new TextBox(),summary=new TextBox();
    readonly CheckBox csv=new CheckBox();
    readonly Label estimate=new Label(),state=new Label();
    readonly List<Control> locked=new List<Control>();
    readonly Button stop=new Button(),open=new Button(),logs=new Button();
    readonly TableLayoutPanel layout=new TableLayoutPanel();
    readonly float dpi;
    CancellationTokenSource cancel;
    string lastFolder="",lastLog="";
    bool closing;
    int Px(int n) { return (int)Math.Round(n*dpi); }
    Label LabelOf(string s,bool bold=false) {
        return new Label {Text=s,AutoSize=true,Anchor=AnchorStyles.Left,ForeColor=ink,
            Font=bold?new Font(Font,FontStyle.Bold):Font, Margin=new Padding(0,Px(4),Px(10),Px(4))};
    }
    void Add(Control c) {
        int row=layout.RowCount++;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        c.Dock=DockStyle.Fill;
        layout.Controls.Add(c,0,row);
    }
    FlowLayoutPanel Row(params Control[] items) {
        var f=new FlowLayoutPanel {AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Margin=Padding.Empty,WrapContents=true};
        foreach(Control c in items) {c.Anchor=AnchorStyles.Left; f.Controls.Add(c);}
        return f;
    }
    Button Btn(Button b,string name,EventHandler handler,bool main=false) {
        b.Text=name; b.AutoSize=true; b.AutoSizeMode=AutoSizeMode.GrowAndShrink;
        b.Margin=new Padding(0,Px(3),Px(8),Px(3)); b.Padding=new Padding(Px(11),Px(4),Px(11),Px(4));
        b.Cursor=Cursors.Hand;
        b.FlatStyle=FlatStyle.Flat;
        b.FlatAppearance.BorderColor=main?green:Color.FromArgb(186,201,211);
        b.BackColor=main?green:Color.White; b.ForeColor=main?Color.White:ink;
        b.Click+=handler;
        return b;
    }
    void PathRow(string title,TextBox box,EventHandler select) {
        var row=new TableLayoutPanel {ColumnCount=3,RowCount=1,AutoSize=true,Margin=Padding.Empty};
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,Px(125)));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(LabelOf(title),0,0);
        box.Anchor=AnchorStyles.Left|AnchorStyles.Right;
        row.Controls.Add(box,1,0);
        var button=Btn(new Button(),"参照…",select);
        row.Controls.Add(button,2,0);
        locked.Add(box);locked.Add(button);
        Add(row);
    }
    void Preview(object sender,EventArgs e) {
        if (rate.SelectedIndex<0||count.SelectedIndex<0) return;
        int n=Acquisition.Depths[count.SelectedIndex], mhz=Acquisition.Rates[rate.SelectedIndex];
        double total=n/(mhz*1000000.0);
        int p=(int)position.Value;
        durations.Text=triggerMode.SelectedIndex>0
            ?String.Format("目安    前 {0}%  {1}     後 {2}%  {3}",p,Units.Time(total*p/100),100-p,Units.Time(total*(100-p)/100))
            :"即時取得では位置を指定できません。";
        estimate.Text=String.Format("1 回 {0:0.######} ms    1 回の最大容量 約 {1:N0} MB  {2}",
            n/(mhz*1000.0), Math.Ceiling(n*(csv.Checked?52.0:4.0)/1000000.0),
            repeats.Value==0?"  停止まで反復。空き容量に注意してください。":
                String.Format("   合計 最大約 {0:N0} MB（取得間に空白あり）",Math.Ceiling(n*(csv.Checked?52.0:4.0)*(double)repeats.Value/1000000.0)));
    }
    void EnableTrigger(bool busy) {
        bool enabled=!busy && triggerMode.SelectedIndex>0;
        triggerChannel.Enabled=position.Enabled=positionBar.Enabled=midpoint.Enabled=enabled;
        durations.ForeColor=enabled?green:Color.DimGray;
    }
    void AddPosition() {
        position.Minimum=positionBar.Minimum=Acquisition.MinPosition;
        position.Maximum=positionBar.Maximum=Acquisition.MaxPosition;
        position.Value=positionBar.Value=Acquisition.DefaultPosition;
        position.Width=Px(59);position.TextAlign=HorizontalAlignment.Right;
        positionBar.Width=Px(195);positionBar.AutoSize=false;positionBar.Height=Px(30);
        positionBar.TickStyle=TickStyle.None;positionBar.LargeChange=10;
        position.AccessibleName=positionBar.AccessibleName="トリガー位置（記録先頭からの割合、%）";
        position.ValueChanged+=delegate {positionBar.Value=(int)position.Value;Preview(null,null);};
        positionBar.ValueChanged+=delegate {position.Value=positionBar.Value;};
        Btn(midpoint,"50% に戻す",delegate {position.Value=Acquisition.DefaultPosition;});
        durations.AutoSize=true;durations.Font=new Font(Font,FontStyle.Bold);
        Add(Row(LabelOf("トリガー位置"),position,LabelOf("%"),positionBar,midpoint,durations));
        EnableTrigger(false);
    }
    public MainWindow(bool testing=false) {
        AutoScaleMode=AutoScaleMode.None;
        Font=new Font("Yu Gothic UI",10F);
        using (var g=CreateGraphics()) dpi=g.DpiX/96F;
        Text="U3 Direct   •   DSLogic U3Pro16   |   "+Acquisition.Version+"  試験版";
        BackColor=Color.FromArgb(245,248,250); ForeColor=ink;
        StartPosition=FormStartPosition.CenterScreen;
        MinimumSize=new Size(Px(660),Px(490));
        var screen=Screen.FromControl(this).WorkingArea;
        ClientSize=new Size(Math.Min(Px(980),screen.Width-Px(50)),Math.Min(Px(824),screen.Height-Px(64)));
        AutoScroll=true;
        layout.AutoSize=true;layout.AutoSizeMode=AutoSizeMode.GrowAndShrink;
        layout.ColumnCount=1;layout.RowCount=0;
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.Dock=DockStyle.Top; layout.Padding=new Padding(Px(22),Px(15),Px(22),Px(18));
        SuspendLayout(); layout.SuspendLayout();
        Controls.Add(layout);
        var heading=LabelOf("U3 Direct     /     DSLogic U3Pro16",true);
        heading.Font=new Font("Segoe UI",17,FontStyle.Bold);
        heading.ForeColor=Color.White; heading.BackColor=ink;
        heading.Margin=Padding.Empty; heading.Padding=new Padding(Px(12),Px(6),0,Px(8));
        Add(heading);
        Add(LabelOf("DSView を終了し、U3Pro16 を 1 台接続してください。USB 接続確認に FPGA ファイルは不要です。"));
        var probe=Btn(new Button(),"1   USB 接続確認",delegate { Run(true); });
        var start=Btn(new Button(),"2   取得して保存",delegate { Run(false); },true);
        Btn(stop,"中止",delegate { if (cancel!=null) { cancel.Cancel(); State("中止処理中…",ink); } });
        Btn(open,"保存先を開く",delegate { Explore(lastFolder,false); });
        Btn(logs,"診断ログを表示",delegate { Explore(lastLog,true); });
        stop.Enabled=open.Enabled=logs.Enabled=false;
        Add(Row(probe,start,stop,open,logs));
        var browse=Btn(new Button(),"保存波形を開く…",delegate { BrowseWave(); });
        var demo=Btn(new Button(),"デモ波形",delegate { ShowWave(WaveData.Demo()); });
        showWave.Text="終了後に波形を表示";showWave.AutoSize=true;showWave.Checked=true;
        Add(Row(browse,demo,showWave,LabelOf("保存波形とデモは USB 接続不要")));
        locked.AddRange(new Control[]{browse,demo,showWave});
        state.AutoSize=true;state.Padding=new Padding(Px(6),Px(5),Px(6),Px(5));
        state.Font=new Font(Font,FontStyle.Bold);
        state.BackColor=Color.FromArgb(228,239,242); state.Margin=new Padding(0,Px(5),0,Px(8));
        State("待機中    •    D0–D15   /   バッファモード",ink);
        Add(state);
        PathRow("FPGA ファイル",resource,delegate {
            using(var d=new OpenFileDialog {Title="公式 DSView の res 内にある "+Device.BitFile+" を選択",
                Filter="U3Pro16 FPGA|DSLogicU3Pro16.bin|DSView|DSView.exe",CheckFileExists=true}) {
                if (d.ShowDialog(this)==DialogResult.OK) resource.Text=d.FileName;
            }
        });
        PathRow("保存フォルダー",folder,delegate {
            using(var d=new FolderBrowserDialog {Description="取得データの保存先",SelectedPath=folder.Text}) {
                if (d.ShowDialog(this)==DialogResult.OK) folder.Text=d.SelectedPath;
            }
        });
        rate.DropDownStyle=count.DropDownStyle=ComboBoxStyle.DropDownList;
        rate.Width=Px(121); count.Width=Px(125); threshold.Width=Px(74);
        foreach(int v in Acquisition.Rates) rate.Items.Add(v+" MS/s");
        foreach(int v in Acquisition.Depths) count.Items.Add(v.ToString("N0"));
        rate.SelectedIndex=3;count.SelectedIndex=0;
        threshold.DecimalPlaces=2;threshold.Increment=0.05M;threshold.Minimum=0.1M;threshold.Maximum=5M;threshold.Value=1.5M;
        csv.Text="変化点 CSV";csv.AutoSize=true;csv.Checked=true;
        rate.SelectedIndexChanged+=Preview;count.SelectedIndexChanged+=Preview;csv.CheckedChanged+=Preview;
        Add(Row(LabelOf("レート"),rate,LabelOf("点数 / ch"),count,LabelOf("しきい値 (V)"),threshold,csv));
        locked.AddRange(new Control[]{probe,start,rate,count,threshold,csv});
        triggerMode.DropDownStyle=triggerChannel.DropDownStyle=ComboBoxStyle.DropDownList;
        triggerMode.Width=Px(129);triggerChannel.Width=Px(82);
        triggerMode.Items.AddRange(new object[]{"即時","立ち上がり ↑","立ち下がり ↓"});
        for(int c=0;c<16;c++) triggerChannel.Items.Add("D"+c);
        triggerMode.SelectedIndex=triggerChannel.SelectedIndex=0;
        triggerMode.SelectedIndexChanged+=delegate {EnableTrigger(cancel!=null);Preview(null,null);};
        repeats.Minimum=0; repeats.Maximum=999; repeats.Value=1;repeats.Width=Px(68);
        repeats.ValueChanged+=Preview;
        Add(Row(LabelOf("トリガー"),triggerMode,triggerChannel,LabelOf("反復回数"),repeats,LabelOf("1＝単発   0＝中止まで反復")));
        locked.AddRange(new Control[]{triggerMode,repeats});
        AddPosition();
        estimate.AutoSize=true;estimate.ForeColor=green;Preview(null,null);Add(estimate);
        Add(LabelOf("チャンネルごとの結果     最初 > 最後     変化回数",true));
        summary.Multiline=true; summary.ReadOnly=true; summary.WordWrap=false;
        summary.ScrollBars=ScrollBars.Horizontal;summary.BackColor=Color.White;
        summary.Font=new Font("Consolas",10F);summary.Height=Px(97);
        summary.Text="D0 - D15     /     --";
        Add(summary);
        Add(LabelOf("診断ログ     USB 処理が異常終了した場合も、最後の処理と終了コードを記録します。",true));
        journal.Multiline=true; journal.ReadOnly=true; journal.WordWrap=false;
        journal.ScrollBars=ScrollBars.Both;journal.BackColor=Color.FromArgb(19,36,53);
        journal.ForeColor=Color.FromArgb(213,236,242);journal.Height=Px(120);
        Add(journal);
        folder.Text=Device.FolderDefault();
        if (!testing) {
            try {
                if (File.Exists(Device.Settings)) {
                    var paths=File.ReadAllLines(Device.Settings);
                    if (paths.Length>=2) {resource.Text=Device.Resolve(paths[0]);folder.Text=paths[1];}
                }
            } catch(Exception) {}
            if (resource.Text.Length==0) resource.Text=Device.Locate();
        }
        if (!testing) try {
            string saved=Path.Combine(Device.AppDir,"capture021.txt");
            if (!File.Exists(saved)) saved=Path.Combine(Device.AppDir,"capture020.txt");
            if (File.Exists(saved)) {
                string[] prev=File.ReadAllLines(saved);
                int r=Array.IndexOf(Acquisition.Rates,Int32.Parse(prev[0]));
                int d=Array.IndexOf(Acquisition.Depths,Int32.Parse(prev[1]));
                decimal mv=Int32.Parse(prev[2])/1000m;
                if (r>=0 && d>=0 && mv>=0.10m && mv<=5m) {
                    rate.SelectedIndex=r;count.SelectedIndex=d;threshold.Value=mv;
                    csv.Checked=prev[3]=="1";
                    int savedPosition;
                    if (prev.Length>4 && Int32.TryParse(prev[4],out savedPosition) && Acquisition.ValidPosition(savedPosition))
                        position.Value=savedPosition;
                }
            }
        } catch(Exception) {}
        if (testing) showWave.Checked=false;
        Preview(null,null);
        Append(resource.Text.Length==0?"必要な場合は DSView の res から "+Device.BitFile+" を指定してください。":"FPGA ファイルを検出しました。");
        FormClosing+=(o,e)=>{ if (cancel!=null) {e.Cancel=true;closing=true;cancel.Cancel();State("処理を中止して終了します…",ink);} };
        layout.ResumeLayout(true);ResumeLayout(true);
    }
    void Explore(string path,bool select) {
        try {
            if (select && File.Exists(path)) Process.Start("explorer.exe","/select,\""+path+"\"");
            else if (Directory.Exists(path)) Process.Start("explorer.exe","\""+path+"\"");
            else throw new IOException("保存先が見つかりません。");
        } catch (Exception e) {MessageBox.Show(this,e.Message,Text);}
    }
    void State(string s,Color color) {state.ForeColor=color;state.Text=s;}
    void Append(string line) {
        if(journal.TextLength>50000) {journal.Select(0,24000);journal.SelectedText="";}
        journal.AppendText(line+Environment.NewLine);
    }
    void ShowWave(WaveData wave) {
        var viewer=new Viewer(wave);
        viewer.Show();
    }
    async void BrowseWave() {
        if (cancel!=null) return;
        using(var d=new OpenFileDialog {Title="U3 Direct の保存波形を開く",
            Filter="U3 Direct|capture*.json;samples*.bin|JSON|*.json|BIN|*.bin"}) {
            if (Directory.Exists(lastFolder)) d.InitialDirectory=lastFolder;
            else if (Directory.Exists(folder.Text)) d.InitialDirectory=folder.Text;
            if (d.ShowDialog(this)!=DialogResult.OK) return;
            string selected=d.FileName;
            cancel=new CancellationTokenSource();SetBusy(true);
            try {
                State("波形を読み込んでいます…",ink);
                WaveData wave=await Task.Run(()=>WaveData.Open(selected,cancel.Token));
                cancel.Token.ThrowIfCancellationRequested();
                ShowWave(wave);State("読み込み完了   "+wave.Name,green);
            } catch(OperationCanceledException) {State("読み込みを中止しました。",ink);}
              catch(Exception ex) {State("波形を開けません。 "+ex.Message,red);}
            finally {Finish();}
        }
    }
    void SetBusy(bool busy) {
        foreach(Control c in locked) c.Enabled=!busy;
        EnableTrigger(busy);
        stop.Enabled=busy;logs.Enabled=!busy && File.Exists(lastLog);open.Enabled=!busy && Directory.Exists(lastFolder);
    }
    void Finish() {
        SetBusy(false);cancel.Dispose();cancel=null;
        if (closing) Close();
    }
    static void CheckSpace(Acquisition a) {
        string root=Path.GetPathRoot(Path.GetFullPath(a.Folder));
        if (!String.IsNullOrEmpty(root) && !root.StartsWith(@"\\")) {
            var drive=new DriveInfo(root);
            if (drive.IsReady && drive.AvailableFreeSpace<((long)a.Count*(a.Csv?52:4)+64L*1024*1024))
                throw new IOException("保存に必要な空き容量が不足しています。");
        }
    }
    internal async Task Perform(bool probe,string exe,bool testing) {
        if (cancel!=null) return;
        var a=new Acquisition {Hz=Acquisition.Rates[rate.SelectedIndex]*1000000,Count=Acquisition.Depths[count.SelectedIndex],
            Channel=triggerChannel.SelectedIndex,Edge=triggerMode.SelectedIndex,Position=(int)position.Value,
            Millivolts=(int)(threshold.Value*1000),Csv=csv.Checked,Resource=resource.Text,Folder=folder.Text.Trim().Trim('"')};
        cancel=new CancellationTokenSource();
        SetBusy(true);
        int max=probe?1:(int)repeats.Value,completed=0;
        journal.Clear();summary.Clear();lastFolder=lastLog="";
        State(probe?"USB 接続を確認中…":"USB 取得中…",ink);
        try {
            if (!probe && String.IsNullOrWhiteSpace(a.Folder)) throw new IOException("保存フォルダーを指定してください。");
            string logdir=testing?Path.Combine(a.Folder,"logs"):Device.Logs;
            Directory.CreateDirectory(logdir);
            lastLog=Path.Combine(logdir,"U3_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff",CultureInfo.InvariantCulture)+"_"+Guid.NewGuid().ToString("N").Substring(0,5)+".log");
            if (!testing) try {File.WriteAllLines(Device.Settings,new[]{a.Resource,a.Folder});} catch (Exception) {}
            if (!testing && !probe) try {
                File.WriteAllLines(Path.Combine(Device.AppDir,"capture021.txt"),new[]{(a.Hz/1000000).ToString(),a.Count.ToString(),a.Millivolts.ToString(),a.Csv?"1":"0",a.Position.ToString()});
            } catch(Exception) {}
            string status=await Task.Run(delegate {
                using(var f=new StreamWriter(lastLog,false,new UTF8Encoding(true))) {
                    f.AutoFlush=true;
                    object sync=new object();
                    bool logFailed=false;
                    Action<string> write=delegate(string s) {
                        string line=DateTime.Now.ToString("HH:mm:ss.fff",CultureInfo.InvariantCulture)+"  "+s;
                        lock(sync) {
                            try {f.WriteLine(line);} catch(IOException) {logFailed=true;}
                            BeginInvoke(new Action<string>(Append),line);
                            if (s.StartsWith("WAIT_EDGE")) BeginInvoke(new Action(delegate { State("トリガー待ち    D"+a.Channel+(a.Edge==1?" ↑":" ↓")+"    位置 "+a.Position+"%    中止できます",ink); }));
                            if (s=="STAGE DATA") BeginInvoke(new Action(delegate {State("USB データ受信中…",ink);}));
                            if (s=="STAGE SAVE") BeginInvoke(new Action(delegate {State("データを保存中…",ink);}));
                        }
                    };
                    try {
                        write("U3 Direct "+Acquisition.Version+"  "+(probe?"--probe":a.Arguments)+"  Windows "+Environment.OSVersion.Version);
                        try {write(Device.WindowsDriver());} catch(Exception) {write("Windows USB 列挙情報なし");}
                        do {
                            cancel.Token.ThrowIfCancellationRequested();
                            if (!probe) CheckSpace(a);
                            Summary result;
                            string saved=Device.Execute(a,probe,exe,write,cancel.Token,out result);
                            if (probe) {
                                write("接続確認完了  EXIT 0 は正常終了です。");
                                return "接続確認完了    次に「2 取得して保存」を押してください。";
                            }
                            lastFolder=saved;completed++;
                            string report=result.Report(),progress="保存完了 "+completed+" 回    "+Path.GetFileName(saved);
                            write(progress+"   CSV rows="+result.Rows);
                            BeginInvoke(new Action(delegate {summary.Text=report;State(progress,green);}));
                            if (max!=0 && completed>=max) break;
                            if (cancel.Token.WaitHandle.WaitOne(300)) cancel.Token.ThrowIfCancellationRequested();
                        } while (true);
                        return "保存完了    "+completed+" 回    "+a.Count.ToString("N0")+" 点 / ch    "+Path.GetFileName(lastFolder)+
                            (a.Edge==0?"":String.Format("    T 検出位置 {0:0.###}%",100.0*a.TriggerIndex/a.Count));
                    } catch(Exception e) {
                        write(e is OperationCanceledException?"CANCELLED":"ERROR "+e.GetType().Name+"  "+e.Message);
                        throw;
                    } finally {
                        if (logFailed) BeginInvoke(new Action<string>(Append),"ログの一部を書き込めません。");
                    }
                }
            });
            State(status,green);
        } catch(OperationCanceledException) {State("中止しました。保存完了 "+completed+" 回",ink);}
          catch(Exception ex) { State(ex.Message+(completed>0?"   保存済み "+completed+" 回":""),red); }
        if (!closing && completed>0 && showWave.Checked) {
            try {
                // The last published folder is complete even when the next capture was cancelled.
                if (cancel.IsCancellationRequested) {cancel.Dispose();cancel=new CancellationTokenSource();}
                stop.Enabled=true;
                WaveData wave=await Task.Run(()=>WaveData.Open(Path.Combine(lastFolder,"capture.json"),cancel.Token));
                if (!closing && !cancel.IsCancellationRequested) ShowWave(wave);
            } catch(OperationCanceledException) {State("表示を中止しました。保存完了 "+completed+" 回",ink);}
              catch(Exception ex) {State("保存済み。表示エラー "+ex.Message,red);}
        }
        Finish();
    }
    internal void Options(int rateMHz,int repetitions,int edge,int ch,int percent=Acquisition.DefaultPosition,int depth=65536) {
        rate.SelectedIndex=Array.IndexOf(Acquisition.Rates,rateMHz);
        triggerMode.SelectedIndex=edge;triggerChannel.SelectedIndex=ch;repeats.Value=repetitions;
        count.SelectedIndex=Array.IndexOf(Acquisition.Depths,depth);
        position.Value=percent;
    }
    internal int TestPosition {get {return (int)position.Value;} set {positionBar.Value=value;}}
    internal bool TestPositionEnabled {get {return position.Enabled && positionBar.Enabled && midpoint.Enabled;}}
    internal string TestTimes {get {return durations.Text;}}
    internal void TestCenter() {midpoint.PerformClick();}
    internal bool TestCsv {set {csv.Checked=value;}}
    internal void CancelRun() {if (cancel!=null) cancel.Cancel();}
    async void Run(bool probe) { await Perform(probe,Device.Helper,false); }
    internal void TestFolder(string path) {folder.Text=path;}
    internal string TestStatus {get {return state.Text;}}
    internal string TestLog {get {return lastLog;}}
    internal string TestOutput {get {return lastFolder;}}
}
internal static class App {
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread] static int Main(string[] args) {
        try {
            SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException+=(o,e)=>MessageBox.Show(e.Exception.Message,"U3 Direct");
            using (var w=new MainWindow()) Application.Run(w);
            return 0;
        } catch(Exception e) {
            MessageBox.Show(e.ToString(),"U3 Direct");
            return 1;
        }
    }
}
}
