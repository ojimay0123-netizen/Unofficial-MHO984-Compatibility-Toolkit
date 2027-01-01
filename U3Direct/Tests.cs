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
            string old=File.ReadAllText(meta).Replace("0.2.0","0.1.0").Replace("  \"trigger_channel\": null, \"trigger_sample\": null,","");
            string numbered=Path.Combine(dir,"capture(7).json");
            File.WriteAllText(numbered,old);
            File.Move(Path.Combine(dir,"samples.bin"),Path.Combine(dir,"samples(7).bin"));
            WaveData wave=WaveData.Open(numbered,CancellationToken.None);
            Check(wave.Count==1048576 && wave.Signals[1].Duty==50 && wave.Trigger==-1,"Original file loading");
            using(var v=new Viewer(wave)) {
                v.Show();WaitPhase(v,"-90.00");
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
        string old=File.ReadAllText(metadata).Replace("0.2.0","0.1.0").Replace("  \"trigger_channel\": null, \"trigger_sample\": null,","");
        File.WriteAllText(metadata,old);
        Check(WaveData.Open(metadata,CancellationToken.None).Hz==125000000,"Immediate 125");
        using (var f=File.OpenWrite(bin)) f.SetLength(4);
        bool failed=false;
        try {WaveData.Open(metadata,CancellationToken.None);} catch(InvalidDataException) {failed=true;}
        Check(failed,"Truncation");
        Console.WriteLine("PASS: 125, 250 and 500 MS/s, rising D0, falling D15, trigger header, repeat and cancellation, size mismatch");
    }
    [STAThread] static int Main(string[] args) {
        var dir=Path.Combine(Path.GetTempPath(),"U3 比較 "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var exe=Path.GetFullPath(args[0]);
            Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("ja-JP");
            using(var w=new MainWindow(true)) {
                w.TestFolder(dir);
                w.Show();Application.DoEvents();
                Shot(w,"start.png");
                TestWave();
                TestLongWave(dir);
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
