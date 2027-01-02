// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Globalization;
using System.Text;
using System.Threading;

namespace Direct {
internal sealed class Acquisition {
    public const string Version = "0.2.1";
    public const int MinPosition=1, MaxPosition=99, DefaultPosition=50;
    public int Position=DefaultPosition;
    public static bool ValidPosition(int v) {return v>=MinPosition && v<=MaxPosition;}
    public int Hz, Count, Millivolts;
    public bool Csv;
    public int Edge,Channel,TriggerIndex=-1;
    public string Mode {get {return Edge==1?"rising":Edge==2?"falling":"immediate";}}
    public string Folder, Resource;
    public static readonly int[] Rates = {1,2,5,10,20,25,50,100,125,250,500};
    public static readonly int[] Depths = {65536,262144,1048576,4194304,8388608,16777216};
    public string Arguments {
        get {
            if (Edge!=0 && !ValidPosition(Position)) throw new InvalidDataException("トリガー位置は 1～99% で指定してください。");
            return String.Format(CultureInfo.InvariantCulture, "--capture {0} {1} {2}",Hz,Count,Millivolts)+
                (Edge==0?"":String.Format(CultureInfo.InvariantCulture," {0} {1} {2}",Channel,Edge,Position));
        }
    }
}
internal sealed class Summary {
    public ushort First, Last;
    public int Rows;
    public int[] Edges = new int[16];
    public string Report() {
        var b = new StringBuilder();
        for (int k=0;k<4;k++) {
            for (int c=k;c<16;c+=4) {
                b.AppendFormat(CultureInfo.InvariantCulture,"D{0,-2} {1}>{2} {3,8}   ",c,
                    (First>>c)&1,(Last>>c)&1,Edges[c]);
            }
            b.AppendLine();
        }
        return b.ToString().TrimEnd();
    }
}
internal static class Export {
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly Encoding Utf8 = new UTF8Encoding(false);
    static void WriteRow(StreamWriter output, int i, int hz, int bits) {
        long ns = (long)i * 1000000000L / hz;
        output.Write((ns/1000000000L).ToString(Inv));
        output.Write('.');
        output.Write((ns%1000000000L).ToString("D9",Inv));
        for (int c=0;c<16;c++) output.Write(((bits>>c)&1)==0?",0":",1");
        output.WriteLine();
    }
    // 128-byte frame = sixteen little-endian channel words (64 instants).
    // Transpose 64x16 in small blocks. Low bit of D0 is sample zero.
    public static Summary Save(string dir, Acquisition a, CancellationToken stop) {
        string raw=Path.Combine(dir,"cross64.raw");
        var s=new Summary();
        using (var input=File.OpenRead(raw)) {
            if (a.Count<=0 || a.Count%1024!=0 || input.Length!=2L*a.Count ||
                a.Hz<=0 || 1000000000%a.Hz!=0)
                throw new InvalidDataException("受信サイズまたはサンプル設定が不正です。");
            using (var binary=new FileStream(Path.Combine(dir,"samples.bin"),FileMode.CreateNew,FileAccess.Write,FileShare.None,65536))
            using (var csv=a.Csv?new StreamWriter(Path.Combine(dir,"changes.csv"),false,Utf8,131072):null) {
                if (csv!=null) {
                    csv.Write("Time(s)");
                    for (int c=0;c<16;c++) csv.Write(",D"+c.ToString(Inv));
                    csv.WriteLine();
                }
                var src=new byte[128];
                var dst=new byte[128];
                for (int block=0;block<a.Count;block+=64) {
                    if ((block&4095)==0) stop.ThrowIfCancellationRequested();
                    int have=0;
                    while (have<128) {
                        int got=input.Read(src,have,128-have);
                        if (got==0) throw new EndOfStreamException("USBデータが途中で終了しました。");
                        have+=got;
                    }
                    for (int j=0;j<64;j++) {
                        int off=j>>3, bit=j&7, value=0;
                        for (int c=0;c<16;c++) value|=((src[c*8+off]>>bit)&1)<<c;
                        dst[2*j]=(byte)value; dst[2*j+1]=(byte)(value>>8);
                        int i=block+j;
                        if (i==0) s.First=s.Last=(ushort)value;
                        int diff=value^s.Last;
                        if (diff!=0) for (int c=0;c<16;c++) s.Edges[c]+=(diff>>c)&1;
                        if (csv!=null && (i==0 || diff!=0 || i==a.Count-1)) {
                            WriteRow(csv,i,a.Hz,value);
                            s.Rows++;
                        }
                        s.Last=(ushort)value;
                    }
                    binary.Write(dst,0,128);
                }
            }
        }
        stop.ThrowIfCancellationRequested();
        if (a.Edge!=0 && (a.TriggerIndex<0 || a.TriggerIndex>=a.Count || !Acquisition.ValidPosition(a.Position)))
            throw new InvalidDataException("トリガー位置を確認できません。");
        string meta=String.Format(Inv,
            "{{\n  \"tool\": \"U3 Direct {0}\",\n  \"device\": \"DSLogic U3Pro16\",\n"+
            "  \"transport\": \"USB\", \"mode\": \"buffer\", \"trigger\": \"{8}\",\n  \"trigger_channel\": {9}, \"trigger_sample\": {10},\n"+
            "  \"trigger_position_percent\": {11},\n"+
            "  \"samplerate_hz\": {1}, \"sample_count\": {2}, \"threshold_mv\": {3},\n"+
            "  \"samples.bin\": \"uint16-le, bit i = Di, t = sample_index / samplerate_hz\",\n"+
            "  \"cross64.raw\": \"16 x uint64-le per 64 samples, D0..D15, LSB first\",\n"+
            "  \"changes_csv_rows\": {4}, \"first\": {5}, \"last\": {6},\n"+
            "  \"edges_D0_to_D15\": [{7}], \"complete\": true\n}}\n",
            Acquisition.Version,a.Hz,a.Count,a.Millivolts,s.Rows,s.First,s.Last,String.Join(",",s.Edges),a.Mode,
            a.Edge==0?"null":a.Channel.ToString(Inv),a.Edge==0?"null":a.TriggerIndex.ToString(Inv),
            a.Edge==0?"null":a.Position.ToString(Inv));
        File.WriteAllText(Path.Combine(dir,"capture.json"),meta,Utf8);
        return s;
    }
}
}
