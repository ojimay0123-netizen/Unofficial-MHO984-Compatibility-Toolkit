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
    static void Shot(MainWindow w,string file) {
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
    [STAThread] static int Main(string[] args) {
        var dir=Path.Combine(Path.GetTempPath(),"U3 比較 "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var exe=Path.GetFullPath(args[0]);
            Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("ja-JP");
            using(var w=new MainWindow(true)) {
                w.TestFolder(dir);
                w.Show();Application.DoEvents();
                Shot(w,"start.png");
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
