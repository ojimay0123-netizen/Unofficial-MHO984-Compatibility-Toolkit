// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Globalization;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Threading;

namespace Direct {
internal sealed class SignalStats {
    public int Edges, Rises, First=-1, Last=-1;
    int totalHigh, start=-1, completeHigh;
    public int Cycles {get {return Math.Max(0,Rises-1);}}
    public double Period {get {return Cycles==0?Double.NaN:(Last-First)/(double)Cycles;}}
    public double Duty {get {return Cycles==0?Double.NaN:100.0*completeHigh/(Last-First);}}
    public double High {get {return Cycles==0?Double.NaN:completeHigh/(double)Cycles;}}
    public void Transition(int i,bool high) {
        ++Edges;
        if (high) {
            if (First<0) First=i;
            ++Rises; Last=start=i; completeHigh=totalHigh;
        } else if (start>=0) { totalHigh+=i-start;start=-1; }
    }
}
internal sealed class Phase {
    // Signed delays in samples: positive when the second channel lags.
    public double Rise,Fall,Period;
    public int Pairs;
    public double Center {get {return (Rise+Fall)*0.5;}}
    public double Degrees(double samples) {
        double v=samples*360.0/Period;
        return v-360.0*Math.Floor((v+180.0)/360.0);
    }
}
internal sealed class WaveData {
    public readonly ushort[] Values;
    readonly ushort[] changes;
    public readonly int Hz, Millivolts, Trigger, TriggerChannel;
    public readonly int RequestedPosition;
    public readonly string Name, Mode;
    public readonly SignalStats[] Signals=new SignalStats[16];
    public int Count {get {return Values.Length;}}
    public double Seconds(double samples) {return samples/Hz;}
    public WaveData(ushort[] values,int hz,int mv,string name,int trigger,int channel,string mode,CancellationToken stop,int requested=-1) {
        Values=values;Hz=hz;Millivolts=mv;Name=name;Trigger=trigger;TriggerChannel=channel;Mode=mode;
        RequestedPosition=requested;
        if (Count<2 || hz<=0) throw new InvalidDataException("波形の長さまたはレートが不正です。");
        var lowest=new byte[65536];
        for(int i=2;i<lowest.Length;i+=2) lowest[i]=(byte)(lowest[i>>1]+1);
        for(int c=0;c<16;c++) Signals[c]=new SignalStats();
        changes=new ushort[(Count+63)/64];
        for(int i=1;i<Count;i++) {
            if ((i&32767)==0) stop.ThrowIfCancellationRequested();
            int v=values[i],diff=v^values[i-1];
            changes[i>>6]|=(ushort)diff;
            while(diff!=0) {
                int c=lowest[diff];
                Signals[c].Transition(i,(v&(1<<c))!=0);
                diff&=diff-1;
            }
        }
    }
    // All channels that changed within the inclusive interval. Short pulses
    // remain visible even when both endpoints have the same logic state.
    public int Changed(int first,int last) {
        int mask=0,i=first+1;
        while(i<=last && (i&63)!=0) {mask|=Values[i]^Values[i-1];i++;}
        for(;i+63<=last;i+=64) mask|=changes[i>>6];
        while(i<=last) {mask|=Values[i]^Values[i-1];i++;}
        return mask;
    }
    public int DefaultSpan {
        get {
            double p=Double.MaxValue;
            foreach(SignalStats s in Signals) if (s.Cycles>0 && s.Period<p) p=s.Period;
            return p==Double.MaxValue ? Count : Math.Min(Count,Math.Max(64,(int)Math.Ceiling(p*8)));
        }
    }
    static int Next(ushort[] v,int bit,int start,bool high,CancellationToken stop) {
        for (int i=start;i<v.Length;i++) {
            if ((i&65535)==0) stop.ThrowIfCancellationRequested();
            if (((v[i]&bit)!=0)==high) return i;
        }
        return v.Length;
    }
    public Phase Measure(int reference,int other,CancellationToken stop) {
        if (reference==other) return null;
        SignalStats a=Signals[reference],b=Signals[other];
        if (a.Cycles<1 || b.Cycles<1 || Math.Abs(a.Cycles-b.Cycles)>1 ||
            Math.Abs(a.Period-b.Period)>0.02*a.Period) return null;
        int ma=1<<reference, mb=1<<other, ra=a.First,rb=b.First, count=0;
        double period=a.Period,initial=rb-ra;
        if (initial>period/2) ra=Next(Values,ma,Next(Values,ma,ra+1,false,stop)+1,true,stop);
        else if (initial< -period/2) rb=Next(Values,mb,Next(Values,mb,rb+1,false,stop)+1,true,stop);
        initial=rb-ra;
        long sumR=0,sumF=0;
        while (ra<Count && rb<Count) {
            int fa=Next(Values,ma,ra+1,false,stop),fb=Next(Values,mb,rb+1,false,stop);
            if (fa>=Count || fb>=Count) break;
            if (Math.Abs(rb-ra-initial)>period/2 || Math.Abs(rb-ra)>period*0.75) return null;
            sumR+=rb-ra;sumF+=fb-fa;count++;
            ra=Next(Values,ma,fa+1,true,stop);
            rb=Next(Values,mb,fb+1,true,stop);
        }
        if (count<1 || count<Math.Max(a.Cycles,b.Cycles)-1) return null;
        return new Phase {Pairs=count,Period=period,Rise=(double)sumR/count,Fall=(double)sumF/count};
    }
    static int Field(Dictionary<string,object> m,string key) {
        object v;
        if (!m.TryGetValue(key,out v) || !(v is int)) throw new InvalidDataException("capture.json の項目が不正です。 "+key);
        return (int)v;
    }
    public static WaveData Open(string file,CancellationToken stop) {
        file=Path.GetFullPath(file);
        string dir=Path.GetDirectoryName(file);
        var match=System.Text.RegularExpressions.Regex.Match(Path.GetFileName(file),
            @"^(?:capture(?<s> ?\(\d+\))?\.json|samples(?<s> ?\(\d+\))?\.bin)$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!match.Success) throw new InvalidDataException("capture.json または samples.bin を選択してください。");
        string suffix=match.Groups["s"].Value;
        string meta=Path.Combine(dir,"capture"+suffix+".json"),bin=Path.Combine(dir,"samples"+suffix+".bin");
        if (!File.Exists(meta) || !File.Exists(bin)) throw new FileNotFoundException("同じフォルダーの capture.json と samples.bin が必要です。");
        if (new FileInfo(meta).Length>65536) throw new InvalidDataException("設定ファイルが大きすぎます。");
        var js=new JavaScriptSerializer {MaxJsonLength=65536,RecursionLimit=8};
        var m=js.Deserialize<Dictionary<string,object>>(File.ReadAllText(meta));
        if (m==null || !m.ContainsKey("device") || (string)m["device"]!="DSLogic U3Pro16" ||
            !m.ContainsKey("complete") || !true.Equals(m["complete"]) ||
            !m.ContainsKey("samples.bin") || !Convert.ToString(m["samples.bin"]).StartsWith("uint16-le"))
            throw new InvalidDataException("U3 Direct の完全な記録を選択してください。");
        int n=Field(m,"sample_count"),hz=Field(m,"samplerate_hz"),mv=Field(m,"threshold_mv");
        if (n<1024 || n>16777216 || n%1024!=0 || hz<1000000 || hz%1000000!=0 ||
            Array.IndexOf(Acquisition.Rates,hz/1000000)<0 || mv<100 || mv>5000)
            throw new InvalidDataException("未対応の点数・しきい値・レートです。");
        string mode=Convert.ToString(m["trigger"]);
        int trigger=-1,ch=-1,requested=-1;
        if (mode!="immediate") {
            trigger=Field(m,"trigger_sample");ch=Field(m,"trigger_channel");
            if ((mode!="rising" && mode!="falling") || trigger<0 || trigger>=n || ch<0 || ch>15)
                throw new InvalidDataException("トリガー情報が不正です。");
            if (m.ContainsKey("trigger_position_percent")) {
                requested=Field(m,"trigger_position_percent");
                if (!Acquisition.ValidPosition(requested)) throw new InvalidDataException("トリガー位置の指定値が不正です。");
            }
        }
        var samples=new ushort[n];
        using(var f=File.OpenRead(bin)) {
            if (f.Length!=2L*n) throw new InvalidDataException("点数と samples.bin のサイズが一致しません。");
            var bytes=new byte[65536];
            for(int read=0;read<2*n;) {
                stop.ThrowIfCancellationRequested();
                int got=f.Read(bytes,0,Math.Min(2*n-read,bytes.Length));
                if (got<=0) throw new EndOfStreamException();
                Buffer.BlockCopy(bytes,0,samples,read,got);read+=got;
            }
        }
        var data=new WaveData(samples,hz,mv,Path.GetFileName(dir)+suffix,trigger,ch,mode,stop,requested);
        var edges=js.ConvertToType<int[]>(m["edges_D0_to_D15"]);
        bool good=edges!=null && edges.Length==16 && Field(m,"first")==samples[0] && Field(m,"last")==samples[n-1];
        for(int i=0;good && i<16;i++) good=edges[i]==data.Signals[i].Edges;
        if (!good) throw new InvalidDataException("JSON と BIN の変化回数または端点が一致しません。ファイルの組を確認してください。");
        return data;
    }
    public static WaveData Demo() {
        var v=new ushort[65536];
        for(int i=0;i<v.Length;i++) {
            int t=i%100;
            v[i]=(ushort)((t<50?1:0)+(t>=25 && t<75?2:0)+(((i/200)&3)<<2));
        }
        return new WaveData(v,100000000,1650,"デモ信号（模擬データ）",32800,0,"rising",CancellationToken.None);
    }
}
internal static class Units {
    public static string Time(double t) {
        double a=Math.Abs(t);
        if (a==0) return "0 ns";
        double scale=a>=1?1:a>=.001?1e3:a>=1e-6?1e6:1e9;
        return (t*scale).ToString(scale==1?"0.#########":scale==1e3?"0.######":"0.###")+(scale==1?" s":scale==1e3?" ms":scale==1e6?" µs":" ns");
    }
    public static string Frequency(double f) {
        return f>=1e6?(f/1e6).ToString("0.######")+" MHz":
            f>=1e3?(f/1e3).ToString("0.###")+" kHz":f.ToString("0.###")+" Hz";
    }
}
}

