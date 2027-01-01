using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using K4os.Compression.LZ4;
using ZstdSharp;

namespace AeroBeta;
internal sealed record CpuResult(byte[] Packed, int OriginalLength, uint Algorithm, double EncodeMs, double DecodeMs, bool Verified);
internal static class CpuCodec
{
    internal const uint Lz4=10, Zstd=11;
    [DllImport("cabinet.dll", SetLastError=true)] static extern bool CreateCompressor(uint alg, IntPtr alloc, out IntPtr handle);
    [DllImport("cabinet.dll", SetLastError=true)] static extern bool CreateDecompressor(uint alg, IntPtr alloc, out IntPtr handle);
    [DllImport("cabinet.dll", SetLastError=true)] static extern bool Compress(IntPtr h, byte[] input, nuint length, byte[]? output, nuint capacity, out nuint written);
    [DllImport("cabinet.dll", SetLastError=true)] static extern bool Decompress(IntPtr h, byte[] input, nuint length, byte[] output, nuint capacity, out nuint written);
    [DllImport("cabinet.dll")] static extern bool CloseCompressor(IntPtr h);
    [DllImport("cabinet.dll")] static extern bool CloseDecompressor(IntPtr h);
    static void Check(bool ok) { if(!ok) throw new Win32Exception(Marshal.GetLastWin32Error()); }
    internal static string Name(uint alg) => alg switch {3=>"XPRESS",4=>"XPRESS Huffman",5=>"LZMS",Lz4=>"LZ4",Zstd=>"Zstandard",_=>"Không rõ"};
    internal static CpuResult Encode(byte[] data,uint algorithm)
    {
        if(data.Length==0) throw new ArgumentException("Dữ liệu rỗng.");
        var sw=Stopwatch.StartNew(); byte[] packed;
        if(algorithm==Lz4) {
            packed=new byte[LZ4Codec.MaximumOutputSize(data.Length)];
            int size=LZ4Codec.Encode(data,0,data.Length,packed,0,packed.Length);
            if(size<=0) throw new InvalidOperationException("LZ4 không nén được.");
            Array.Resize(ref packed,size);
        } else if(algorithm==Zstd) {
            using var codec=new Compressor(3);
            packed=codec.Wrap(data).ToArray();
        } else {
            Check(CreateCompressor(algorithm,IntPtr.Zero,out var h));
            try {
                Compress(h,data,(nuint)data.Length,null,0,out var required);
                if(required==0 || required>int.MaxValue) throw new InvalidOperationException("Không xác định được kích thước nén.");
                packed=new byte[(int)required];
                Check(Compress(h,data,(nuint)data.Length,packed,(nuint)packed.Length,out var size));
                Array.Resize(ref packed,(int)size);
            } finally {CloseCompressor(h);}
        }
        sw.Stop(); double encodeMs=sw.Elapsed.TotalMilliseconds;
        sw.Restart(); var restored=Decode(packed,data.Length,algorithm); sw.Stop();
        return new(packed,data.Length,algorithm,encodeMs,sw.Elapsed.TotalMilliseconds,data.AsSpan().SequenceEqual(restored));
    }
    internal static byte[] Decode(byte[] packed,int length,uint algorithm)
    {
        if(algorithm==Lz4) {
            var output=new byte[length];
            if(LZ4Codec.Decode(packed,0,packed.Length,output,0,length)!=length) throw new InvalidOperationException("LZ4 khôi phục không đúng.");
            return output;
        }
        if(algorithm==Zstd) {
            using var codec=new Decompressor();
            var output=codec.Unwrap(packed).ToArray();
            if(output.Length!=length) throw new InvalidOperationException("Zstandard khôi phục không đúng.");
            return output;
        }
        Check(CreateDecompressor(algorithm,IntPtr.Zero,out var h));
        try {var output=new byte[length]; Check(Decompress(h,packed,(nuint)packed.Length,output,(nuint)length,out var size));
            if(size!=(nuint)length) throw new InvalidOperationException("Kích thước khôi phục không đúng."); return output;
        } finally {CloseDecompressor(h);}
    }
    internal static CpuResult Measure(byte[] data,uint algorithm) => Encode(data,algorithm);
}
internal static class Samples
{
    internal static byte[] Make(int bytes,int pattern)
    {
        var data=new byte[bytes]; var rng=new Random(42);
        if(pattern==2) {rng.NextBytes(data); return data;}
        if(pattern==1) {var phrase=Encoding.UTF8.GetBytes("AERO Beta 0.2 — dữ liệu mẫu lặp lại. "); for(int i=0;i<bytes;i++) data[i]=phrase[i%phrase.Length]; return data;}
        rng.NextBytes(data);
        for(int i=0;i+4<=bytes;i+=4) if((i/4)%8>=2) Array.Clear(data,i,4);
        return data;
    }
}