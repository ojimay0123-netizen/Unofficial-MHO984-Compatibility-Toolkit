// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.Web.Script.Serialization;

namespace Direct {
internal static class Tests {
    static void Check(bool ok,string cause) { if (!ok) throw new Exception(cause); }
    static void Pump(Task t) {
        while (!t.IsCompleted) {Application.DoEvents();Thread.Sleep(10);}
        t.GetAwaiter().GetResult();
        Application.DoEvents();
    }
    static void Shot(Form w,string file) {
        using(var bmp=new Bitmap(w.Width,w.Height)) {
            w.DrawToBitmap(bmp,new Rectangle(0,0,w.Width,w.Height));
            bmp.Save(file,System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static void Validate(string dir) {
        Check(Directory.Exists(dir),"No capture output");
        var data=File.ReadAllBytes(Path.Combine(dir,"samples.bin"));
        Check(data.Length==131072,"Length");
        for (int i=0;i<65536;i++) Check(BitConverter.ToUInt16(data,i*2)==i,"Channel mismatch at "+i);
        var text=File.ReadAllLines(Path.Combine(dir,"changes.csv"));
        Check(text.Length==65537 && text[1].StartsWith("0.000000000,0,0,") &&
              text[2].StartsWith("0.000000100,1,0,") && text[65536].StartsWith("0.006553500,1,1,"),"CSV mismatch");
        var m=new JavaScriptSerializer().Deserialize<System.Collections.Generic.Dictionary<string,object>>(File.ReadAllText(Path.Combine(dir,"capture.json")));
        Check((bool)m["complete"] && (int)m["sample_count"]==65536 && (int)m["samplerate_hz"]==10000000,"JSON mismatch");
        Check(m["trigger_position_percent"]==null && m["trigger_sample"]==null,"Immediate trigger metadata");
        Check(!Directory.Exists(Path.Combine(dir,"res")),"Leftover firmware");
        Console.WriteLine("PASS: all 65,536 states, timing, metadata and channels");
    }
    static void TestWave() {
        Console.WriteLine("TEST: begin viewer");
        using (var watchdog=new System.Threading.Timer(delegate(object state) {
            Console.Error.WriteLine("FAIL: viewer did not complete after 45 seconds"); Environment.Exit(72);
        },null,45000,Timeout.Infinite)) {
        var w=WaveData.Demo();
        var token=CancellationToken.None;
        Check(w.Signals[0].Period==100 && w.Signals[0].Duty==50 && w.Signals[0].High==50,"Demo stats");
        Phase p=w.Measure(0,1,token),reverse=w.Measure(1,0,token);
        Check(p.Rise==25 && p.Fall==25 && p.Degrees(p.Center)==90 && reverse.Degrees(reverse.Center)==-90,"90 degree phase");
        Check(w.Measure(0,2,token)==null && w.Measure(5,6,token)==null,"Incompatible signals");
        var special=new ushort[65536];
        special[16384]=0x8000;
        var sparse=new WaveData(special,500000000,1500,"sparse",-1,-1,"immediate",token);
        Check(sparse.Changed(0,65535)==0x8000 && sparse.Changed(16385,65535)==0 &&
              sparse.Changed(0,16383)==0 && sparse.Signals[15].Edges==2,"Sparse pulse retention");
        using(var v=new Viewer(w)) {
            v.Show();Application.DoEvents();
            Pump(Task.Delay(200));
            Check(v.PhaseText.Contains("90.00"),"Phase label: "+v.PhaseText);
            v.Plot.Window(0,w.Count);
            Check(v.Plot.Span==w.Count,"Fit");
            v.Plot.Zoom(.5,.5);
            Check(v.Plot.Span==w.Count/2 && v.Plot.Start==w.Count/4,"Zoom anchor");
            v.Plot.ResetView();v.Plot.A=w.Trigger-25;v.Plot.B=w.Trigger+25;v.Plot.ZoomAB();
            Check(v.Plot.Start<=v.Plot.A && v.Plot.Start+v.Plot.Span>v.Plot.B,"AB");
            v.Plot.ResetView(); v.ClientSize=new Size(1290,850);Application.DoEvents();
            Shot(v,"viewer.png");
            v.ActiveOnly=true;v.ClientSize=new Size(980,680);Application.DoEvents();
            Shot(v,"active.png");
            int hardware=w.Trigger;
            v.Plot.Window(0,w.Count);v.Plot.A=w.Count/4;v.Plot.UseA();
            v.Plot.A+=100;v.Plot.ResetView();
            Check(v.Plot.Zero==w.Count/4 && v.Plot.Start+v.Plot.Span/2==v.Plot.Zero && w.Trigger==hardware,"Manual zero");
            v.Plot.Window(0,w.Count);v.Plot.ResetCursors();Application.DoEvents();
            Shot(v,"manual.png");
            v.Plot.RestoreZero();v.Plot.ResetView();
            Check(v.Plot.Zero==w.Trigger && v.Plot.ManualTrigger<0,"Restore hardware zero");
            Console.WriteLine("TEST: reverse channels");
            v.Pair(1,0);
            Console.WriteLine("TEST: process selection");
            Pump(Task.Delay(250));
            Console.WriteLine("TEST: phase " + v.PhaseText);
            Check(v.PhaseText.Contains("-90.00"),"Reverse phase label");
            Shot(v,"reverse.png");
            Console.WriteLine("TEST: close viewer");
            v.Close();
        }
        }
        Console.WriteLine("PASS: sparse D15, frequency, duty, signed phase, zoom and AB cursors");
    }
    static void WaitPhase(Viewer v,string target) {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds<5000 && !v.PhaseText.Contains(target)) {
            Application.DoEvents();Thread.Sleep(15);
        }
        Check(v.PhaseText.Contains(target),"Expected "+target+" but read "+v.PhaseText);
    }
    // Exercise the same click handlers that update the cursor text and the window.
    static void ClickSample(TraceCanvas plot,int sample,MouseButtons button) {
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        int x=Enumerable.Range(0,plot.Width).First(pixel=>plot.IndexAt(pixel)==sample);
        var e=new MouseEventArgs(button,1,x,plot.Height/2,0);
        foreach(var name in new[]{"OnMouseDown","OnMouseUp"})
            typeof(TraceCanvas).GetMethod(name,flags).Invoke(plot,new object[]{e});
        Application.DoEvents();
    }
    static void TestSections() {
        var token=CancellationToken.None;
        var demo=WaveData.Demo();
        var ab=demo.Analyze(MeasureScope.Between,-1,400,100,0,1,token);
        Check(ab.Count==301 && ab.First==100 && ab.Last==400 && ab.Signals[0].Edges==7 &&
              ab.Signals[0].Duty==50 && ab.Signals[0].High==50 && ab.Signals[0].Cycles==3 &&
              ab.Phase.Pairs==3 && ab.Phase.Degrees(ab.Phase.Center)==90,"Inclusive reversed A-B");
        var shortAB=demo.Analyze(MeasureScope.Between,-1,100,249,0,1,token);
        Check(shortAB.Phase.Pairs==1 && shortAB.Signals[0].Edges==3,"Do not pair falls beyond B");
        Check(demo.Analyze(MeasureScope.Between,-1,201,201,0,1,token).Count==0,"A=B");
        Check(demo.Analyze(MeasureScope.Before,-1,0,0,0,1,token).Count==0,"Need T");
        Check(demo.Analyze(MeasureScope.Before,0,0,0,0,1,token).Count==0,"No samples before first point");
        var tail=demo.Analyze(MeasureScope.After,demo.Count-1,0,0,0,1,token);
        Check(tail.Count==1 && tail.Phase==null && tail.Signals[0].Cycles==0,"Last point");
        Check(demo.Analyze(MeasureScope.Shared,-1,0,0,0,0,token).Error!=null,"Same channel");
        Check(demo.Analyze(MeasureScope.Shared,-1,0,0,0,15,token).Error!=null,"Flat channel");
        // Two non-overlapping bursts and a third, partially overlapping channel.
        var burst=new ushort[5000];
        for(int i=0;i<burst.Length;i++) {
            if((i>=100 && i<1000 || i>=3000 && i<4800) && i%100<50) burst[i]|=1;
            if(i>=1200 && i<2800 && i%100<50) burst[i]|=2;
            if(i>=300 && i<4400 && i%100<50) burst[i]|=4;
        }
        var piece=new WaveData(burst,100000000,1500,"分離した信号",-1,-1,"immediate",token);
        Check(piece.Analyze(MeasureScope.Shared,-1,0,0,0,1,token).Error!=null,"Gap must not bridge bursts");
        var best=piece.Analyze(MeasureScope.Shared,-1,0,0,0,2,token);
        Check(best.First==3000 && best.Last==4350 && best.Phase.Pairs==14 && best.Phase.Center==0,"Longest overlap");
        using(var v=new Viewer(piece)) {
            v.Show();Application.DoEvents();v.Scope=MeasureScope.Before;
            Check(v.BoundsText.Contains("仮T") && v.Plot.Selected.Count==0,"Immediate needs manual T");
            v.Plot.A=1200;v.Plot.UseA();
            Check(v.Plot.Selected.Last==1199 && v.StatsText.Contains("Low"),"Before virtual trigger");
            v.Scope=MeasureScope.After;
            Check(v.Plot.Selected.Signals[1].First==1200 && v.Plot.Selected.First==1200,"Include virtual T");
            v.Plot.RestoreZero();
            Check(v.Plot.Selected.Count==0 && v.BoundsText.Contains("仮T"),"Remove virtual trigger");
            v.Scope=MeasureScope.Between;
            v.Plot.A=600;v.Plot.B=200;v.Plot.Window(0,900);
            Check(v.Plot.Selected.Count==401 && v.Plot.Selected.Signals[0].Period==100,"A/B cursor updates");
            v.Plot.ShowMeasurement();
            Check(v.Plot.Start==200 && v.Plot.Span==401,"Fit bounds");
            v.Plot.ResetView();Check(v.Plot.A==600 && v.Plot.B==200,"Keep measurement while recentering");
            v.Plot.B=600;v.Plot.Window(0,900);
            Check(v.Plot.Selected.Count==0 && v.BoundsText.Contains("別の位置"),"Equal cursor explanation");
            v.Scope=MeasureScope.Shared;
            Check(v.Plot.Selected.Count==0 && v.PhaseText.Contains("—"),"No stale measurement");
            v.Pair(0,2);Check(v.Plot.Selected.First==3000 && v.Plot.Selected.Last==4350,"Recompute common after channel change");
            v.Close();
        }
        // Artificial late D0, free-running D1, exactly 12 samples advance in 50.
        var values=new ushort[1<<22];
        int t=values.Length*92/100/50*50;
        for(int i=0;i<values.Length;i++)
            values[i]=(ushort)((i>=t && i%50<25?1:0)+((i+12)%50<25?2:0));
        var w=new WaveData(values,500000000,1650,"試験信号（模擬データ）",t,0,"rising",token,92);
        var before=w.Analyze(MeasureScope.Before,t,0,0,0,1,token);
        var after=w.Analyze(MeasureScope.After,t,0,0,0,1,token);
        Check(before.Signals[0].Edges==0 && before.Phase==null && before.Signals[1].Period==50,"Pre trigger");
        Check(before.Count+after.Count==values.Length && after.Signals[0].First==t && after.Signals[0].Duty==50,"Partition at T");
        for(int c=0;c<16;c++)
            Check(before.Signals[c].Edges+after.Signals[c].Edges==w.Signals[c].Edges,"Edge partition");
        Check(w.Measure(0,1,token)==null && after.Phase.Center==-12 && after.Phase.Pairs==6710,"Overlap after T");
        bool stopped=false;
        try {w.Analyze(MeasureScope.Shared,t,0,0,0,1,new CancellationToken(true));}
        catch(OperationCanceledException) {stopped=true;}
        Check(stopped,"Cancellation");
        using(var v=new Viewer(w)) {
            v.Show();Application.DoEvents();
            v.ActiveOnly=true;
            v.ClientSize=new Size(1230,735);
            v.Scope=MeasureScope.Before;v.Scope=MeasureScope.After;v.Scope=MeasureScope.Shared;
            WaitPhase(v,"-86.40");
            Check(v.Plot.Selected.First==t && v.Plot.Selected.Phase.Pairs==6710,"Common measurement");
            v.Plot.ResetView();Application.DoEvents();Shot(v,"scope-shared.png");
            v.Scope=MeasureScope.After;v.Plot.Window(0,w.Count);WaitPhase(v,"-86.40");
            Check(v.Plot.Selected.Last==w.Count-1,"After T ends at last sample");
            v.Plot.ResetView();
            v.Scope=MeasureScope.Between;Application.DoEvents();
            ClickSample(v.Plot,t+30,MouseButtons.Left);
            ClickSample(v.Plot,t+180,MouseButtons.Right);
            var line=v.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<Label>()
                .Single(label=>label.Text.Contains("[0x")).Text;
            Check(v.Plot.A==t+30 && v.Plot.B==t+180 && line.Contains("60 ns") &&
                  line.Contains("360 ns") && line.Contains("300 ns") &&
                  v.BoundsText.StartsWith("60 ns") && v.BoundsText.Contains("360 ns"),
                  "Cursor times and A-B measurement bounds: "+line+" / "+v.BoundsText);
            Console.WriteLine("PASS: left and right click handlers, cursor times and measured window");
            Check(v.Plot.Selected.Count==151 && v.Plot.Selected.Phase.Pairs==3,"Selected 3 pulses");
            Shot(v,"scope-ab.png");
            v.Pair(1,0);WaitPhase(v,"(86.40");
            v.Scope=MeasureScope.Shared;v.Scope=MeasureScope.Before;v.Scope=MeasureScope.Entire;
            WaitPhase(v,"共通区間");
            Check(v.Plot.Selected.Count==w.Count,"Last request wins");
            v.Scope=MeasureScope.Shared;
            v.Close();Pump(Task.Delay(150));
        }
        Console.WriteLine("PASS: five measurement scopes, edge ownership, A/B limits, missing and virtual T, disconnected bursts, late D0, signed phase, 6710 pairs, cancellation");
    }
    static void TestLongWave(string root) {
        Console.WriteLine("TEST: 1,048,576 samples per channel / 0.1.0 format");
        using (var watchdog=new System.Threading.Timer(delegate(object state) {
            Console.Error.WriteLine("FAIL: long record viewer timed out");Environment.Exit(73);
        },null,45000,Timeout.Infinite)) {
            string dir=Path.Combine(root,"旧形式");
            Directory.CreateDirectory(dir);
            var config=new Acquisition {Count=1048576,Hz=100000000,Millivolts=1650,Csv=false};
            // Synthetic pulses: D1 leads D0 by 25 samples. Use raw bitplanes as input.
            byte[] raw=new byte[config.Count*2];
            for(int i=0;i<config.Count;i++) {
                int address=i/64*128+(i%64)/8;
                byte bit=(byte)(1<<(i%8));
                if ((i+75)%100<50) raw[address]|=bit;
                if (i%100<50) raw[address+8]|=bit;
            }
            File.WriteAllBytes(Path.Combine(dir,"cross64.raw"),raw);
            Export.Save(dir,config,CancellationToken.None);
            string meta=Path.Combine(dir,"capture.json");
            string old=Legacy(File.ReadAllText(meta));
            string numbered=Path.Combine(dir,"capture(7).json");
            File.WriteAllText(numbered,old);
            File.Move(Path.Combine(dir,"samples.bin"),Path.Combine(dir,"samples(7).bin"));
            WaveData wave=WaveData.Open(numbered,CancellationToken.None);
            Check(wave.Count==1048576 && wave.Signals[1].Duty==50 && wave.Trigger==-1,"Original file loading");
            using(var v=new Viewer(wave)) {
                v.Show();WaitPhase(v,"-90.00");
                v.Plot.A=wave.Count-1;v.Plot.UseA();v.Plot.ResetView();
                Check(v.Plot.Zero==wave.Count-1 && v.Plot.Start+v.Plot.Span==wave.Count,"Manual trigger at last point");
                v.Plot.RestoreZero();
                Check(v.Plot.Zero==0 && wave.Trigger<0,"Restore immediate origin");
                Console.WriteLine("TEST: long wave D0 reference " +v.PhaseText);
                v.Pair(1,0);WaitPhase(v,"(90.00");
                Console.WriteLine("TEST: long wave D1 reference " +v.PhaseText);
                v.Plot.Window(0,wave.Count);v.Refresh();
                v.ActiveOnly=true;v.Plot.ResetView();v.Refresh();
                v.Pair(0,1);v.Pair(1,0);v.Pair(0,1);
                WaitPhase(v,"-90.00");
                Shot(v,"long.png");
                v.Close();
            }
        }
        Console.WriteLine("PASS: long record loading, D1 lead, repeated asynchronous phase selection and full view");
    }
    static string Legacy(string json) {
        return json.Replace(Acquisition.Version,"0.1.0").Replace("  \"trigger_position_percent\": null,","")
            .Replace("  \"trigger_channel\": null, \"trigger_sample\": null,","");
    }
    static void TestPositions(MainWindow w,string exe,string dir) {
        Check(!w.TestPositionEnabled && w.TestPosition==50,"Immediate controls");
        w.Options(100,1,1,0,80,8388608);
        Check(w.TestPositionEnabled && w.TestTimes.Contains("67.108864 ms") &&
            w.TestTimes.Contains("16.777216 ms"),"Pre/post times "+w.TestTimes);
        w.TestPosition=95;
        Check(w.TestPosition==95 && w.TestTimes.Contains("95%"),"Slider synchronization");
        w.TestCenter();Check(w.TestPosition==50,"Reset to 50%");
        w.Options(500,1,1,0,95,16777216);
        Check(w.TestTimes.Contains("31.87671 ms"),"High rate timing "+w.TestTimes);
        w.TestFolder(@"C:\Captures\U3Direct");
        w.ClientSize=new Size(980,824);Application.DoEvents();Shot(w,"position.png");
        w.TestFolder(dir);
        for (int p=1;p<=99;p++) {
            w.TestPosition=p;
            Check(w.TestPosition==p && w.TestTimes.Contains("前 "+p+"%"),"1 percent step");
        }
        foreach(int invalid in new[]{0,100,-1,101}) {
            bool rejected=false;
            try {string cmd=new Acquisition {Edge=1,Position=invalid}.Arguments;}
            catch(InvalidDataException) {rejected=true;}
            Check(rejected,"Invalid UI argument");
        }
        var basic=new Acquisition {Count=65536,Hz=500000000,Millivolts=1650,Position=95};
        Check(basic.Arguments=="--capture 500000000 65536 1650","No trigger arguments in immediate mode");
        string args=basic.Arguments+" 0 1";
        Environment.SetEnvironmentVariable("U3_TEST","rise500");
        string cli=Path.Combine(dir,"cli");Directory.CreateDirectory(cli);
        foreach(string bad in new[]{"0","100","-1","3.5","junk","4294967295"}) {
            bool code=false;
            try {Device.Run(exe,args+" "+bad,cli,s=>{if(s=="RESULT 2")code=true;},CancellationToken.None,5000);}
            catch(IOException) {}
            Check(code && !File.Exists(Path.Combine(cli,"cross64.raw")),"Invalid CLI position "+bad);
        }
        bool def=false;
        Device.Run(exe,args,cli,s=>{if(s=="TRIGGER index=32769")def=true;},CancellationToken.None,5000);
        Check(def,"Legacy command defaults to 50%");
        foreach(int p in new[]{1,10,25,37,50,75,80,90,95,99}) {
            bool falling=p==10 || p==37 || p==80 || p==99;
            int depth=p==95?16777216:p==37?1048576:65536;
            Environment.SetEnvironmentVariable("U3_TEST",falling?"fall250":"rise500");
            Environment.SetEnvironmentVariable("U3_TEST_POSITION",p.ToString(CultureInfo.InvariantCulture));
            w.Options(falling?250:500,p==75?2:1,falling?2:1,falling?15:0,p,depth);
            w.TestCsv=false;
            var t=w.Perform(false,exe,true);
            Check(!w.TestPositionEnabled,"Busy position control");Pump(t);
            Check(w.TestPositionEnabled && w.TestOutput.Length!=0,"USB position "+p+" failed: "+File.ReadAllText(w.TestLog));
            string path=Path.Combine(w.TestOutput,"capture.json");
            WaveData data=WaveData.Open(path,CancellationToken.None);
            int expected=(int)((long)depth*p/100/64*64)+(falling?0:1);
            Check(data.Count==depth && data.Trigger==expected && data.RequestedPosition==p,"Requested and physical positions");
            int mask=falling?32768:1;
            Check(((data.Values[expected]&mask)==0)==falling &&
                  ((data.Values[expected-1]&mask)!=0)==falling,"Edge at actual position");
            if (p==37) {
                using (var v=new Viewer(data)) {
                    v.Show();v.Plot.Window(0,data.Count);v.ActiveOnly=true;
                    v.Plot.ResetCursors();Application.DoEvents();Shot(v,"positionsaved.png");v.Close();
                }
                string old=File.ReadAllText(path).Replace(Acquisition.Version,"0.2.0").Replace("  \"trigger_position_percent\": 37,","");
                File.WriteAllText(path,old);
                WaveData legacy=WaveData.Open(path,CancellationToken.None);
                Check(legacy.RequestedPosition<0 && legacy.Trigger==expected,"0.2.0 hardware trigger");
            }
            Console.WriteLine("PASS: FPGA position "+p+"% samples="+depth+" header="+expected);
        }
        Environment.SetEnvironmentVariable("U3_TEST_POSITION",null);
        w.TestCsv=true;
        w.Options(10,1,0,0);
        Check(!w.TestPositionEnabled,"No position on immediate");
    }
    static void TestOptions(MainWindow w,string exe,string dir) {
        int initial=Directory.GetDirectories(dir,"U3_*").Length;
        Environment.SetEnvironmentVariable("U3_TEST","rise500");
        w.Options(500,2,1,0);
        Pump(w.Perform(false,exe,true));
        Check(Directory.GetDirectories(dir,"U3_*").Length==initial+2,"Repeated capture: "+File.ReadAllText(w.TestLog));
        var data=WaveData.Open(Path.Combine(w.TestOutput,"capture.json"),CancellationToken.None);
        Check(data.Hz==500000000 && data.Trigger==32769 && data.Mode=="rising" && data.Values[data.Trigger]==32769,"Rising edge");
        Check(File.ReadLines(Path.Combine(w.TestOutput,"changes.csv")).Skip(2).First().StartsWith("0.000000002,"),"2 ns");
        Environment.SetEnvironmentVariable("U3_TEST","fall250");
        w.Options(250,1,2,15);Pump(w.Perform(false,exe,true));
        Check(!String.IsNullOrEmpty(w.TestOutput),"Falling capture: "+File.ReadAllText(w.TestLog));
        data=WaveData.Open(Path.Combine(w.TestOutput,"samples.bin"),CancellationToken.None);
        Check(data.TriggerChannel==15 && data.Mode=="falling" && data.Trigger==32768 && data.Values[data.Trigger]==0,"Falling edge");
        Environment.SetEnvironmentVariable("U3_TEST","invalid-trigger");
        w.Options(500,1,1,0);Pump(w.Perform(false,exe,true));
        Check(String.IsNullOrEmpty(w.TestOutput) && File.ReadAllText(w.TestLog).Contains("EXIT 29 "),"Invalid trigger");
        Environment.SetEnvironmentVariable("U3_TEST","wait");
        Task t=w.Perform(false,exe,true);Pump(Task.Delay(500));w.CancelRun();Pump(t);
        Check(String.IsNullOrEmpty(w.TestOutput) && !Directory.GetDirectories(dir,"*.partial").Any() &&
            w.TestStatus.Contains("中止"),"Edge cancellation");
        Environment.SetEnvironmentVariable("U3_TEST","super");
        w.Options(125,1,0,0);Pump(w.Perform(false,exe,true));
        string metadata=Path.Combine(w.TestOutput,"capture.json"),bin=Path.Combine(w.TestOutput,"samples.bin");
        string old=Legacy(File.ReadAllText(metadata));
        File.WriteAllText(metadata,old);
        Check(WaveData.Open(metadata,CancellationToken.None).Hz==125000000,"Immediate 125");
        using (var f=File.OpenWrite(bin)) f.SetLength(4);
        bool failed=false;
        try {WaveData.Open(metadata,CancellationToken.None);} catch(InvalidDataException) {failed=true;}
        Check(failed,"Truncation");
        Console.WriteLine("PASS: 125, 250 and 500 MS/s, rising D0, falling D15, trigger header, repeat and cancellation, size mismatch");
    }
    static void TestRecovery(string dir,string exe) {
        string dest=Path.Combine(dir,"test-blocked");
        var a=new Acquisition {Folder=dest,Hz=500000000,Count=65536,Millivolts=1650,Edge=1,Channel=0};
        string backup=null;
        bool failed=false;
        Environment.SetEnvironmentVariable("U3_TEST","rise500");
        try {
            Summary summary;
            Device.Execute(a,false,exe,delegate(string line) {
                if (line.StartsWith("TRIGGER requested=")) {
                    Directory.Delete(dest);File.WriteAllText(dest,"blocked");
                }
                const string prefix="保存未完了。受信した RAW の退避先  ";
                if (line.StartsWith(prefix)) backup=line.Substring(prefix.Length);
            },CancellationToken.None,out summary);
        } catch(IOException) {failed=true;}
        Check(failed && backup!=null && File.Exists(backup) && new FileInfo(backup).Length==2*a.Count,"Recovered RAW");
        File.Delete(backup);Directory.Delete(Path.GetDirectoryName(backup));
        Environment.SetEnvironmentVariable("U3_TEST","super");
        Console.WriteLine("PASS: retained complete USB data on destination failure");
    }
    [STAThread] static int Main(string[] args) {
        // Run under the same persistent UI message loop as U3Direct.exe.
        // DoEvents outside a loop can remove the WinForms synchronization
        // context between awaits, leaving continuations on worker threads.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Control.CheckForIllegalCrossThreadCalls=true;
        int result=1;
        EventHandler run=null;
        run=delegate {
            Application.Idle-=run;
            try {result=RunAll(args);}
            finally {Application.ExitThread();}
        };
        Application.Idle+=run;
        Application.Run();
        return result;
    }
    static int RunAll(string[] args) {
        var dir=Path.Combine(Path.GetTempPath(),"U3 比較 "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            var exe=Path.GetFullPath(args[0]);
            Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("ja-JP");
            using(var w=new MainWindow(true)) {
                w.TestFolder(dir);
                w.Show();Application.DoEvents();
                Shot(w,"start.png");
                TestWave();
                TestSections();
                for(int pass=0;pass<3;pass++) TestLongWave(Path.Combine(dir,"legacy-"+pass));
                string cases=Path.Combine(dir,"position-tests");Directory.CreateDirectory(cases);
                TestPositions(w,exe,cases);
                w.TestFolder(dir);
                TestRecovery(dir,exe);
                Pump(w.Perform(true,Device.Helper,true));
                Console.WriteLine(File.ReadAllText(w.TestLog));
                Check(File.ReadAllText(w.TestLog).Contains("RESULT 11"),"Unplugged USB not recognized");
                foreach (var failure in new[]{"busy","cold","unplug","version","exit"}) {
                    Environment.SetEnvironmentVariable("U3_TEST",failure);
                    Pump(w.Perform(false,exe,true));
                    string log=File.ReadAllText(w.TestLog);
                    int code=failure=="busy"?14:failure=="cold"?17:failure=="unplug"?26:failure=="version"?16:99;
                    Check(log.Contains("EXIT "+code+" ") && w.Visible && String.IsNullOrEmpty(w.TestOutput) &&
                        !Directory.GetDirectories(dir,"*.partial").Any() && !Directory.GetDirectories(dir,"U3_*").Any(),"Failure case "+failure+"\n"+log);
                    Console.WriteLine("PASS: "+failure+" -> "+code+", GUI alive and no incomplete dataset");
                }
                foreach(string speed in new[]{"high","super"}) {
                    Environment.SetEnvironmentVariable("U3_TEST",speed);
                    Pump(w.Perform(false,exe,true));
                    Console.WriteLine(File.ReadAllText(w.TestLog));
                    Validate(w.TestOutput);
                    Check(w.TestStatus.Contains("保存完了"),"UI completion");
                }
                Shot(w,"success.png");
                TestOptions(w,exe,dir);
                w.Close();
            }
            var a=new Acquisition {Folder=dir,Hz=100000000,Count=1048576,Millivolts=1500,Csv=false};
            var res=Path.Combine(dir,"日本語 res");
            Directory.CreateDirectory(res);
            File.WriteAllBytes(Path.Combine(res,Device.BitFile),new byte[2048]);
            a.Resource=res;
            Summary result;
            string done=Device.Execute(a,false,exe,Console.WriteLine,CancellationToken.None,out result);
            Check(!File.Exists(Path.Combine(done,"changes.csv")) && !Directory.Exists(Path.Combine(done,"res")) &&
                result.Edges[0]==1048575 && result.Edges[15]==31,"Multi-block capture");
            Console.WriteLine("PASS: multiple transfers, Unicode resource and output, CSV off");
            string flat=Path.Combine(dir,"flat");
            Directory.CreateDirectory(flat);
            a.Csv=true; a.Count=65536;
            File.WriteAllBytes(Path.Combine(flat,"cross64.raw"),new byte[a.Count*2]);
            result=Export.Save(flat,a,CancellationToken.None);
            Check(result.Rows==2 && result.Edges.Sum()==0,"Constant capture");
            Console.WriteLine("PASS: constant signal with start and end");
            bool canceled=false;
            var token=new CancellationTokenSource();
            try {Device.Execute(a,false,exe,s=>{if (s.Contains("STAGE CONFIG")) token.Cancel();},token.Token,out result);}
            catch(OperationCanceledException) {canceled=true;}
            Check(canceled && !Directory.GetDirectories(dir,"*.partial").Any(),"Cancel");
            Console.WriteLine("PASS: cancellation cleanup");
            return 0;
        } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
          finally {Directory.Delete(dir,true);}
    }
}
}
