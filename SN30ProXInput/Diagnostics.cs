using HidSharp;
using HidSharp.Reports;

namespace SN30ProXInput;

/// <summary>
/// --dump: prints every report the controller declares (input / output / feature) and then
/// logs each distinct raw input report for a while. Used to find unmapped buttons, rumble
/// and battery data.
/// </summary>
static class Diagnostics
{
    public static void Dump(int seconds)
    {
        var dev = DeviceList.Local.GetHidDevices(Hid.Vendor8BitDo).FirstOrDefault();
        if (dev == null) { Console.WriteLine("No 8BitDo controller found."); return; }

        Console.WriteLine($"{dev.GetProductName()} [{dev.VendorID:X4}:{dev.ProductID:X4}]");
        Console.WriteLine($"Max report lengths: input {dev.GetMaxInputReportLength()}, output {dev.GetMaxOutputReportLength()}, feature {dev.GetMaxFeatureReportLength()}");

        var rd = dev.GetReportDescriptor();
        foreach (var item in rd.DeviceItems)
        {
            Console.WriteLine("Collection: " + string.Join(",", item.Usages.GetAllValues().Select(u => $"0x{u:X8}")));
            Print("Input", item.InputReports);
            Print("Output", item.OutputReports);
            Print("Feature", item.FeatureReports);
        }

        if (!dev.TryOpen(out HidStream stream)) { Console.WriteLine("Could not open device."); return; }
        using (stream)
        {
            // feature reports, if any, may carry battery/firmware info
            foreach (var r in rd.FeatureReports)
            {
                try
                {
                    var buf = new byte[dev.GetMaxFeatureReportLength()];
                    buf[0] = r.ReportID;
                    stream.GetFeature(buf);
                    Console.WriteLine($"Feature {r.ReportID}: {Convert.ToHexString(buf)}");
                }
                catch (Exception e) { Console.WriteLine($"Feature {r.ReportID}: read failed ({e.GetType().Name})"); }
            }

            Console.WriteLine($"Logging input reports for {seconds}s (only changes)...");
            stream.ReadTimeout = 250;
            var input = new byte[dev.GetMaxInputReportLength()];
            string last = "";
            var end = DateTime.UtcNow.AddSeconds(seconds);
            var start = DateTime.UtcNow;
            while (DateTime.UtcNow < end)
            {
                int n;
                try { n = stream.Read(input, 0, input.Length); }
                catch (TimeoutException) { continue; }
                string hex = Convert.ToHexString(input, 0, n);
                // ignore stick jitter: compare everything except the 8 stick bytes
                string key = n > 12 ? hex[..8] + hex[24..] : hex;
                if (key == last) continue;
                last = key;
                Console.WriteLine($"{(DateTime.UtcNow - start).TotalSeconds,6:0.00}s id={input[0]} {hex}");
            }
        }
    }

    /// <summary>--rumble-test HEX MS: send output report 1 with the given payload bytes, wait, then send zeros.</summary>
    public static void RumbleTest(string hex, int ms)
    {
        var dev = DeviceList.Local.GetHidDevices(Hid.Vendor8BitDo).FirstOrDefault();
        if (dev == null) { Console.WriteLine("No 8BitDo controller found."); return; }
        if (!dev.TryOpen(out HidStream stream)) { Console.WriteLine("Could not open device."); return; }
        using (stream)
        {
            var payload = Convert.FromHexString(hex);
            var buf = new byte[dev.GetMaxOutputReportLength()];
            buf[0] = 1;
            Array.Copy(payload, 0, buf, 1, Math.Min(payload.Length, buf.Length - 1));
            try
            {
                stream.Write(buf);
                Console.WriteLine($"sent {Convert.ToHexString(buf, 0, 9)}");
                Thread.Sleep(ms);
                Array.Clear(buf, 1, buf.Length - 1);
                stream.Write(buf);
                Console.WriteLine("sent stop");
            }
            catch (Exception e) { Console.WriteLine($"write failed: {e.GetType().Name}: {e.Message}"); }
        }
    }

    static void Print(string kind, IEnumerable<Report> reports)
    {
        foreach (var r in reports)
        {
            Console.WriteLine($"  {kind} report id={r.ReportID} length={r.Length}");
            foreach (var di in r.DataItems)
            {
                var u = di.Usages.GetAllValues().Take(3).Select(x => $"0x{x:X8}");
                Console.WriteLine($"     usages[{string.Join(",", u)}{(di.Usages.GetAllValues().Count() > 3 ? ",..." : "")}] x{di.ElementCount} bits={di.ElementBits} range={di.LogicalMinimum}..{di.LogicalMaximum} {(di.IsConstant ? "const" : "data")}");
            }
        }
    }
}
