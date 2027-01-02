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
internal enum MeasureScope { Entire, Before, After, Between, Shared }
internal sealed class Measurement {
    // Both endpoints are included. Position i owns the transition from i-1 to i.
    public int First,Last;
    public int Count {get {return Last-First+1;}}
    public SignalStats[] Signals;
    public Phase Phase;
    public string Error;
    public Measurement(int first,int last) {First=first;Last=last;}
    public Measurement(string error) {First=0;Last=-1;Error=error;}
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
        changes=new ushort[(Count+63)/64];
        Scan(0,Count-1,Signals,changes,stop);
    }
    static readonly byte[] lowest=LowestBits();
    static byte[] LowestBits() {
        var result=new byte[65536];
        for(int i=2;i<result.Length;i+=2) result[i]=(byte)(result[i>>1]+1);
        return result;
    }
    void Scan(int first,int last,SignalStats[] signals,ushort[] index,CancellationToken stop) {
        stop.ThrowIfCancellationRequested();
        for(int c=0;c<16;c++) signals[c]=new SignalStats();
        for(int i=Math.Max(1,first);i<=last;i++) {
            if ((i&16383)==0) stop.ThrowIfCancellationRequested();
            int v=Values[i],diff=v^Values[i-1];
            if(index!=null) index[i>>6]|=(ushort)diff;
            while(diff!=0) {
                int c=lowest[diff];
                signals[c].Transition(i,(v&(1<<c))!=0);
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
    int Next(int bit,int start,bool high,int end,CancellationToken stop) {
        for (int i=start;i<end;i++) {
            if ((i&16383)==0) stop.ThrowIfCancellationRequested();
            if (((Values[i]&bit)!=0)==high) return i;
        }
        return end;
    }
    int NextRise(int bit,int rise,int end,CancellationToken stop) {
        int fall=Next(bit,rise+1,false,end,stop);
        return Next(bit,fall+1,true,end,stop);
    }
    // Sample periods by cycle number, not by elapsed time. A long idle gap
    // then has the weight of one cycle. Storage is bounded for deep buffers.
    int TypicalPeriod(int c,CancellationToken stop) {
        SignalStats s=Signals[c];
        int stride=(s.Cycles+256)/257;
        int[] periods=new int[257];
        int count=0,prev=s.First;
        for (int i=0;i<s.Cycles;i++) {
            int rise=NextRise(1<<c,prev,Count,stop);
            if(i%stride==0) periods[count++]=rise-prev;
            prev=rise;
        }
        Array.Sort(periods,0,count);
        return periods[(count-1)/2];
    }
    struct Train {
        public int Start,Last;
        public Train(int start,int last) {Start=start;Last=last;}
    }
    IEnumerable<Train> Trains(int c,CancellationToken stop) {
        if(Signals[c].Cycles<1) yield break;
        int bit=1<<c,period=TypicalPeriod(c,stop);
        int first=-1,last=-1,rises=0;
        for(int i=1;i<Count;i++) {
            if((i&16383)==0) stop.ThrowIfCancellationRequested();
            if(((Values[i]^Values[i-1])&bit)==0) continue;
            if(first<0 || 2*(i-last)>3*period) {
                if(rises>=2) yield return new Train(first,last);
                first=i;rises=0;
            }
            if((Values[i]&bit)!=0) rises++;
            last=i;
        }
        if(rises>=2) yield return new Train(first,last);
    }
    bool HasCycle(int c,int first,int last,CancellationToken stop) {
        int rises=0,bit=1<<c;
        for(int i=first;i<=last;i++) {
            if((i&16383)==0) stop.ThrowIfCancellationRequested();
            if((Values[i]&bit)!=0 && (Values[i-1]&bit)==0 && ++rises==2) return true;
        }
        return false;
    }
    // Intersect sorted, disjoint pulse trains. Never concatenate bursts.
    Measurement Shared(int a,int b,CancellationToken stop) {
        if(a==b) return new Measurement("共通区間には異なる 2 ch を選んでください。");
        Measurement best=new Measurement("2 ch に完全な周期が重なる区間がありません。");
        using(var x=Trains(a,stop).GetEnumerator())
        using(var y=Trains(b,stop).GetEnumerator()) {
            bool moreX=x.MoveNext(),moreY=y.MoveNext();
            while(moreX && moreY) {
                var u=x.Current;var v=y.Current;
                int first=Math.Max(u.Start,v.Start),last=Math.Min(u.Last,v.Last);
                if(last-first+1>best.Count && HasCycle(a,first,last,stop) && HasCycle(b,first,last,stop))
                    best=new Measurement(first,last);
                if(u.Last<=v.Last) moreX=x.MoveNext();
                if(v.Last<=u.Last) moreY=y.MoveNext();
            }
        }
        return best;
    }
    Measurement Resolve(MeasureScope scope,int trigger,int left,int right,int a,int b,CancellationToken stop) {
        switch(scope) {
        case MeasureScope.Entire: return new Measurement(0,Count-1);
        case MeasureScope.Before:
        case MeasureScope.After:
            if(trigger<0 || trigger>=Count) return new Measurement("即時取得です。A を置き「A を仮T に」を押してください。");
            if(scope==MeasureScope.After) return new Measurement(trigger,Count-1);
            if(trigger==0) return new Measurement("T より前にサンプルがありません。");
            return new Measurement(0,trigger-1);
        case MeasureScope.Between:
            if(left==right) return new Measurement("A と B を別の位置に置いてください。");
            if(Math.Min(left,right)<0 || Math.Max(left,right)>=Count) throw new ArgumentOutOfRangeException();
            return new Measurement(Math.Min(left,right),Math.Max(left,right));
        case MeasureScope.Shared: return Shared(a,b,stop);
        default: throw new ArgumentOutOfRangeException("scope");
        }
    }
    public Measurement Analyze(MeasureScope scope,int trigger,int left,int right,int a,int b,CancellationToken stop) {
        stop.ThrowIfCancellationRequested();
        var window=Resolve(scope,trigger,left,right,a,b,stop);
        if(window.Error!=null) return window;
        if(window.Count==Count) window.Signals=Signals;
        else {
            window.Signals=new SignalStats[16];
            Scan(window.First,window.Last,window.Signals,null,stop);
        }
        window.Phase=Pair(a,b,window.Signals,window.Last+1,stop);
        return window;
    }
    public Phase Measure(int reference,int other,CancellationToken stop) {
        return Pair(reference,other,Signals,Count,stop);
    }
    Phase Pair(int reference,int other,SignalStats[] stats,int end,CancellationToken stop) {
        if (reference==other) return null;
        SignalStats a=stats[reference],b=stats[other];
        if (a.Cycles<1 || b.Cycles<1 || Math.Abs(a.Cycles-b.Cycles)>1 ||
            Math.Abs(a.Period-b.Period)>0.02*a.Period) return null;
        int ma=1<<reference, mb=1<<other, ra=a.First,rb=b.First, count=0;
        double period=a.Period,initial=rb-ra;
        if (initial>period/2) ra=NextRise(ma,ra,end,stop);
        else if (initial< -period/2) rb=NextRise(mb,rb,end,stop);
        initial=rb-ra;
        long sumR=0,sumF=0;
        while (ra<end && rb<end) {
            int fa=Next(ma,ra+1,false,end,stop),fb=Next(mb,rb+1,false,end,stop);
            if (fa>=end || fb>=end) break;
            if (Math.Abs(rb-ra-initial)>period/2 || Math.Abs(rb-ra)>period*0.75) return null;
            sumR+=rb-ra;sumF+=fb-fa;count++;
            ra=Next(ma,fa+1,true,end,stop);
            rb=Next(mb,fb+1,true,end,stop);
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

