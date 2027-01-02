// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace Direct {
internal static class Device {
    internal const string BitFile = "DSLogicU3Pro16.bin";
    static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static readonly string AppDir = Path.Combine(Local,"U3Direct");
    internal static readonly string Logs = Path.Combine(AppDir,"logs");
    internal static readonly string Settings = Path.Combine(AppDir,"paths.txt");
    internal static readonly string Helper = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"usb","u3usb.exe");
    internal static string FolderDefault() {
        string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(String.IsNullOrEmpty(docs)?AppDir:docs,"U3Direct");
    }
    internal static string Resolve(string entry) {
        string p=entry.Trim().Trim('"');
        if (p.Length==0) return "";
        if (File.Exists(p)) {
            if (String.Equals(Path.GetFileName(p),BitFile,StringComparison.OrdinalIgnoreCase)) return Path.GetFullPath(p);
            if (!String.Equals(Path.GetFileName(p),"DSView.exe",StringComparison.OrdinalIgnoreCase)) return "";
            p=Path.GetDirectoryName(Path.GetFullPath(p));
        }
        foreach (string rel in new[]{"","res","share/DSView/res","../share/DSView/res"}) {
            string name=Path.Combine(p,rel,BitFile);
            if (File.Exists(name)) return Path.GetFullPath(name);
        }
        return "";
    }
    internal static string Locate() {
        var roots=new List<string>();
        roots.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"res"));
        foreach(string env in new[]{"ProgramFiles","ProgramFiles(x86)","LOCALAPPDATA"}) {
            string root=Environment.GetEnvironmentVariable(env);
            if (String.IsNullOrEmpty(root)) continue;
            foreach(string rel in new[]{"DSView","DreamSourceLab/DSView","Programs/DSView"}) roots.Add(Path.Combine(root,rel));
        }
        foreach (var h in new[]{Registry.LocalMachine,Registry.CurrentUser}) {
            foreach (string key in new[]{@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                                          @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"}) {
                try {
                    using(var hive=h.OpenSubKey(key)) {
                        if (hive==null) continue;
                        foreach (string sub in hive.GetSubKeyNames()) using(var k=hive.OpenSubKey(sub)) {
                            if (k==null || !Convert.ToString(k.GetValue("DisplayName")).StartsWith("DSView",StringComparison.OrdinalIgnoreCase)) continue;
                            string path=Convert.ToString(k.GetValue("InstallLocation"));
                            if (!String.IsNullOrEmpty(path)) roots.Add(path);
                        }
                    }
                } catch (Exception) { /* Manual selection stays available. */ }
            }
        }
        foreach(string root in roots) try {
            string r=Resolve(root);
            if (r.Length>0) return r;
        } catch(Exception) {}
        return "";
    }
    // Present USB nodes only. Read the target driver service, never a serial number.
    [StructLayout(LayoutKind.Sequential)]
    struct Info { public uint size; public Guid guid; public uint instance; public IntPtr reserved; }
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr SetupDiGetClassDevs(IntPtr guid,string type,IntPtr owner,uint flags);
    [DllImport("setupapi.dll")]
    static extern bool SetupDiEnumDeviceInfo(IntPtr set,uint i,ref Info info);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode)]
    static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set,ref Info info,uint key,out uint type,
                                                        [Out] byte[] data,uint len,out uint needed);
    [DllImport("setupapi.dll")]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    static string Property(IntPtr set,ref Info i,uint k) {
        var buffer=new byte[4096]; uint type,needed;
        return SetupDiGetDeviceRegistryProperty(set,ref i,k,out type,buffer,(uint)buffer.Length,out needed)
            ? Encoding.Unicode.GetString(buffer,0,(int)needed).TrimEnd('\0'):"";
    }
    internal static string WindowsDriver() {
        IntPtr set=SetupDiGetClassDevs(IntPtr.Zero,"USB",IntPtr.Zero,6);
        if (set==new IntPtr(-1)) return "Windows USB 情報を取得できません。";
        try {
            var b=new List<string>();
            var info=new Info(); info.size=(uint)Marshal.SizeOf(info);
            for (uint i=0; SetupDiEnumDeviceInfo(set,i,ref info);i++) {
                if (Property(set,ref info,1).IndexOf(@"USB\VID_2A0E&PID_002A",StringComparison.OrdinalIgnoreCase)<0) continue;
                string service=Property(set,ref info,4);
                b.Add(service.Length>0?service:"ドライバー名なし");
            }
            return b.Count==0 ? "Windows で対象の USB ID を検出できません。" :
                "Windows USB 2A0E:002A  ドライバー  "+String.Join(", ",b);
        } finally { SetupDiDestroyDeviceInfoList(set); }
    }
    internal static string Reason(int code) {
        switch(code) {
            case 2:return "取得条件が不正です。";
            case 10:return "USB ライブラリを初期化できません。";
            case 11:return "U3Pro16 が見つかりません。USB ケーブルとドライバーを確認してください。";
            case 12:return "U3Pro16 を 1 台だけ接続してください。";
            case 13:return "USB を開けません。DSView を終了し、公式ドライバーを確認してください。";
            case 14:return "USB を占有できません。DSView など測定ソフトを閉じてください。";
            case 15:return "機器が応答しません。公式 DSView で接続を確認してください。";
            case 16:return "機器のファームウェアまたは FPGA と本ツールの版が合いません。";
            case 17:return "公式 DSView の res 内の "+BitFile+" を指定してください。";
            case 18:return "USB の接続速度が非対応です。USB 3 端子に直接接続してください。";
            case 20:return "初期化できません。DSView の res とログの OPEN を確認してください。";
            case 21:return "チャンネルまたは取得条件の設定に失敗しました。";
            case 22:return "FPGA に取得条件を転送できません。";
            case 23:return "機器が取得開始コマンドに応答しません。";
            case 24:return "取得ヘッダーを受信できません。ログの HEADER を確認してください。";
            case 25:return "取得ヘッダーが不正、または全サンプルを取得できませんでした。";
            case 26:return "データ転送が中断されました。ログの DATA を確認してください。";
            case 27:return "機器の停止を確認できません。";
            case 28:return "トリガー待ちがタイムアウトしました。信号・方向・しきい値を確認してください。";
            case 29:return "トリガーの検出または位置を確認できません。";
            case 30:return "データを保存できません。空き容量と書き込み権限を確認してください。";
            case 40:return "中止しました。";
            case unchecked((int)0xc0000135):return "必要な DLL がありません。ZIP 全体を展開し直してください。";
            case unchecked((int)0xc0000005):return "USB プロセスが異常終了しました。最後の STAGE を確認してください。";
            default:return "USB プロセスが終了しました。診断ログを確認してください。";
        }
    }
    internal static void Run(string exe,string args,string work,Action<string> log,CancellationToken stop,int maxMs) {
        stop.ThrowIfCancellationRequested();
        if (!File.Exists(exe)) throw new FileNotFoundException("usb フォルダーの u3usb.exe がありません。ZIP 全体を展開してください。");
        var psi=new ProcessStartInfo(exe,args) { WorkingDirectory=work,UseShellExecute=false,
            RedirectStandardError=true,CreateNoWindow=true,StandardErrorEncoding=Encoding.UTF8 };
        using(var p=new Process()) {
            p.StartInfo=psi;
            bool complete=false;
            p.ErrorDataReceived+=(o,e)=> { if (e.Data!=null) { if (e.Data=="RESULT 0") complete=true; log(e.Data); } };
            if (!p.Start()) throw new IOException("USB プロセスを開始できません。");
            bool expired=false;
            try {
                p.BeginErrorReadLine();
                var sw=Stopwatch.StartNew();
                long end=-1;
                while (!p.WaitForExit(100)) {
                    if (end<0 && (stop.IsCancellationRequested || sw.ElapsedMilliseconds>maxMs)) {
                        expired=!stop.IsCancellationRequested;
                        end=sw.ElapsedMilliseconds+4000;
                        log(expired?"TIMEOUT":"CANCEL");
                        File.WriteAllText(Path.Combine(work,"cancel.flag"),"1");
                    }
                    if (end>=0 && sw.ElapsedMilliseconds>end) {
                        log("USB プロセスを停止します。");
                        try { p.Kill(); } catch (InvalidOperationException) {}
                        break;
                    }
                }
                p.WaitForExit();
            } finally {
                if (!p.HasExited) try {p.Kill();p.WaitForExit(2000);} catch(InvalidOperationException) {}
            }
            int code=p.ExitCode;
            log(String.Format(CultureInfo.InvariantCulture,"EXIT {0} (0x{0:X8})",code));
            stop.ThrowIfCancellationRequested();
            if (expired) throw new TimeoutException("機器の応答がタイムアウトしました。");
            if (code!=0) throw new IOException(Reason(code));
            if (!complete) throw new InvalidDataException("USB プロセスの完了応答がありません。");
        }
    }
    static void RetryIO(Action action,CancellationToken stop) {
        for(int attempt=0;;attempt++) {
            stop.ThrowIfCancellationRequested();
            try {action();return;}
            catch(IOException) {if(attempt>=4) throw;}
            catch(UnauthorizedAccessException) {if(attempt>=4) throw;}
            stop.WaitHandle.WaitOne(75<<attempt);
        }
    }
    static void Cleanup(string path,Action<string> log) {
        try {
            RetryIO(delegate {if (Directory.Exists(path)) Directory.Delete(path,true);},CancellationToken.None);
        } catch(Exception) {log("一時フォルダーを削除できませんでした。 "+path);}
    }
    internal static string Execute(Acquisition a,bool probe,string exe,Action<string> log,CancellationToken stop,out Summary result) {
        string id=DateTime.Now.ToString("yyyyMMdd_HHmmss",CultureInfo.InvariantCulture)+"_"+Guid.NewGuid().ToString("N").Substring(0,8);
        string root=probe?Path.GetTempPath():Path.GetFullPath(a.Folder);
        string dir=Path.Combine(root,".U3_"+id+".partial");
        string done=Path.Combine(root,"U3_"+id);
        result=null;
        // The worker needs res/ only during USB I/O. Keep its files outside
        // the destination, which may be watched by a sync application.
        string work=Path.Combine(Path.GetTempPath(),"U3Direct_"+Guid.NewGuid().ToString("N"));
        bool staged=false,received=false;
        if (!probe) {
            if (Directory.Exists(dir) || Directory.Exists(done)) throw new IOException("作業フォルダーが既に存在します。");
            Directory.CreateDirectory(root);
        }
        Directory.CreateDirectory(work);
        try {
            string res=Path.Combine(work,"res");
            if (!probe && !String.IsNullOrWhiteSpace(a.Resource)) {
                string file=Resolve(a.Resource);
                if (file.Length==0) throw new FileNotFoundException(Reason(17));
                long size=new FileInfo(file).Length;
                if (size<1024 || size>16777216) throw new InvalidDataException(Reason(17));
                Directory.CreateDirectory(res);
                string copy=Path.Combine(res,BitFile);
                File.Copy(file,copy);
                File.SetAttributes(copy,FileAttributes.Normal);
                log("FPGA リソースあり  "+size+" bytes");
            } else if (!probe) log("FPGA リソースの指定なし。初期化済みの機器のみ取得できます。");
            a.TriggerIndex=-1;
            Run(exe,probe?"--probe":a.Arguments,work,delegate(string line) {
                const string prefix="TRIGGER index=";
                int index;
                if (line.StartsWith(prefix,StringComparison.Ordinal) &&
                    Int32.TryParse(line.Substring(prefix.Length),NumberStyles.None,CultureInfo.InvariantCulture,out index))
                    a.TriggerIndex=index;
                log(line);
            },stop,probe?15000:55000);
            if (probe) return null;
            if (a.Edge!=0) {
                if (a.TriggerIndex<0 || a.TriggerIndex>=a.Count) throw new InvalidDataException(Reason(29));
                log(String.Format(CultureInfo.InvariantCulture,"TRIGGER requested={0}% actual={1:0.######}% pre_samples={2} post_samples_including_T={3}",
                    a.Position,100.0*a.TriggerIndex/a.Count,a.TriggerIndex,a.Count-a.TriggerIndex));
            }
            string raw=Path.Combine(work,"cross64.raw");
            if (new FileInfo(raw).Length!=2L*a.Count) throw new InvalidDataException(Reason(26));
            received=true;
            log("16 ch のサンプルを保存しています。");
            Directory.CreateDirectory(dir);
            staged=true;
            File.Copy(raw,Path.Combine(dir,"cross64.raw"));
            result=Export.Save(dir,a,stop);
            RetryIO(delegate {Directory.Move(dir,done);},stop);
            staged=false;
            return done;
        } catch(Exception ex) {
            if (received && !(ex is OperationCanceledException)) {
                // Keep the complete USB payload for recovery if publishing failed.
                log("保存未完了。受信した RAW の退避先  "+Path.Combine(work,"cross64.raw"));
                Cleanup(Path.Combine(work,"res"),log);
                work=null;
            }
            throw;
        } finally {
            if (staged) Cleanup(dir,log);
            if (work!=null) Cleanup(work,log);
        }
    }
}
}
