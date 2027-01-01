using System.Text;

namespace AeroBeta;
internal static class SelfTest
{
    internal static int Run(string path)
    {
        var log=new StringBuilder("AERO Beta 0.2 self-test\n"); bool ok=true;
        try {
            var m=MemoryStatus.Read(); log.AppendLine($"RAM: {m.TotalPhysical} bytes; load {m.Load}%");
            using(var monitor=new VramMonitor()) log.AppendLine($"VRAM usage: {monitor.Read()?.ToString() ?? "unavailable"}");
            log.AppendLine($"VRAM capacity: {GpuBridge.DedicatedTotal()} bytes");
            foreach(int length in new[]{1,127,128,1025,1048576}) foreach(int pattern in new[]{0,1,2}) foreach(uint alg in new uint[]{CpuCodec.Lz4,CpuCodec.Zstd,3,4,5}) {
                var data=Samples.Make(length,pattern); var r=CpuCodec.Measure(data,alg);
                if(!r.Verified) throw new Exception($"CPU mismatch {length}/{pattern}/{alg}");
                log.AppendLine($"CPU OK {CpuCodec.Name(alg)} length={length} pattern={pattern} packed={r.Packed.Length}");
            }
        } catch(Exception e) {ok=false; log.AppendLine("CPU/monitor FAIL: "+e);}
        try {
            var info=GpuBridge.Info(); log.AppendLine($"GPU: {info.Name} {info.DedicatedBytes} bytes");
            foreach(int length in new[]{1,127,128,1025,1048576}) foreach(int pattern in new[]{0,1,2}) {
                var data=Samples.Make(length,pattern); var (session,stats)=GpuBridge.Compress(data);
                using(session) {var restored=session.Restore();
                    if(!data.AsSpan().SequenceEqual(restored.Data)) throw new Exception($"GPU mismatch {length}/{pattern}");
                    log.AppendLine($"GPU OK length={length} pattern={pattern} packed={stats.CompressedBytes} encodeMs={stats.EncodeMs:F2} decodeMs={restored.Ms:F2}");}
            }
        } catch(Exception e) {ok=false; log.AppendLine("GPU FAIL: "+e);}
        log.AppendLine(ok ? "PASS" : "FAIL");
        try {File.WriteAllText(path,log.ToString(),Encoding.UTF8);} catch {return 2;}
        return ok ? 0 : 1;
    }
}