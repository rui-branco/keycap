using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Keycap.Tests
{
    /// <summary>
    /// How Keycap.Gamma keeps the original ramps in gamma.txt and remembers
    /// displays that refuse a ramp, driven through reflection. The file is
    /// pointed at a fresh temp folder before anything else, so the real
    /// gamma.txt is never read or written. Every device named is one that does
    /// not exist (\\.\DISPLAY99), for which CreateDC fails, except in
    /// WrongMonitorNeverWritten: that one reads the first real display's ramp,
    /// checks Gamma left it alone, and always sets the ramp it read back
    /// afterwards - nothing else is ever written to a real display. Every
    /// check says PASS or FAIL and names itself, and the exit code is 0 only
    /// when they all hold.
    /// </summary>
    static class GammaTests
    {
        const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string Device = @"\\.\DISPLAY99";

        static readonly Type GammaType = typeof(Gamma);
        static readonly Type EntryType = GammaType.GetNestedType("Entry", BindingFlags.NonPublic);
        static readonly Type RampType = GammaType.GetNestedType("Ramp", BindingFlags.NonPublic);
        static readonly FieldInfo FileField = GammaType.GetField("_file", Statics);
        static readonly FieldInfo LoadedField = GammaType.GetField("_loaded", Statics);
        static readonly FieldInfo KnownField = GammaType.GetField("_known", Statics);
        static readonly FieldInfo RefusedField = GammaType.GetField("_refused", Statics);
        static readonly MethodInfo SaveMethod = GammaType.GetMethod("Save", Statics);
        static readonly MethodInfo InterfacePathMethod = typeof(Brightness).GetMethod("InterfacePath", Statics);

        // The test's own view of a display's ramp: 768 entries, red, green
        // then blue, the same layout as Gamma's Ramp.
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateDC(string driver, string device, string output, IntPtr initData);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool GetDeviceGammaRamp(IntPtr dc, [In, Out] ushort[] ramp);
        [DllImport("gdi32.dll")] static extern bool SetDeviceGammaRamp(IntPtr dc, [In] ushort[] ramp);

        static int _failures;

        static void Check(bool ok, string name)
        {
            if (ok) Console.WriteLine("PASS " + name);
            else { _failures++; Console.WriteLine("FAIL " + name); }
        }

        static int Main()
        {
            // First of all: from here on Gamma reads and writes a file of the
            // tests' own. The class constructor is run first, so it cannot
            // set the real path back over this one afterwards.
            string dir = Path.Combine(Path.GetTempPath(), "keycap-gamma-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "gamma.txt");
            RuntimeHelpers.RunClassConstructor(GammaType.TypeHandle);
            FileField.SetValue(null, file);
            if ((string)FileField.GetValue(null) != file)
            {
                Console.WriteLine("FAIL could not point Gamma._file at " + file + " - nothing else run");
                Directory.Delete(dir, true);
                return 1;
            }

            try
            {
                NoFile();
                LoadFromFile(file);
                RestoreKeepsUnconfirmed(file);
                SaveDeletesWhenEmpty(file);
                RoundTrip(file);
                RefusalsSurviveScanForKept();
                RefusedAnswersAtOnce();
                ForgetRefusalsClears();
                WrongMonitorNeverWritten();
            }
            catch (Exception ex)
            {
                Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                _failures++;
                Console.WriteLine("FAIL threw " + inner.GetType().Name + ": " + inner.Message);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }

            if (_failures == 0) Console.WriteLine("ALL PASS");
            else Console.WriteLine(_failures + " FAILED");
            return _failures == 0 ? 0 : 1;
        }

        // ---- checks ---------------------------------------------------------

        static void NoFile()
        {
            Check(!Gamma.IsApplied("p1"), "no gamma.txt: IsApplied(p1) is false");
        }

        static void LoadFromFile(string file)
        {
            ushort[][] ramp = Recognisable();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# written by GammaTests");
            sb.AppendLine("p1 " + Device + " " + Hex(ramp));
            sb.AppendLine("bad " + Device + " " + Hex(ramp).Substring(4) + "ZZZZ");
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
            Reset();

            Check(Gamma.IsApplied("p1"), "loaded: IsApplied(p1) is true");
            Check(!Gamma.IsApplied("bad"), "loaded: the malformed line is skipped");

            object entry = Known()["p1"];
            Check(entry != null && (string)EntryType.GetField("Device").GetValue(entry) == Device,
                  "loaded: p1's device is " + Device);
            Check(entry != null && SameRamp(Channels(entry), ramp), "loaded: p1's original is the ramp written");
            Check(entry != null && (int)EntryType.GetField("Percent").GetValue(entry) == 100,
                  "loaded: p1's percent is 100");
        }

        static void RestoreKeepsUnconfirmed(string file)
        {
            Check(!Gamma.Restore("p1"), "Restore(p1) on a device that cannot be opened is false");
            Check(Gamma.IsApplied("p1"), "Restore(p1) unconfirmed: p1 is still applied");
            Check(File.Exists(file) && File.ReadAllText(file).Contains("p1 " + Device + " " + Hex(Recognisable())),
                  "Restore(p1) unconfirmed: gamma.txt still holds p1");
        }

        static void SaveDeletesWhenEmpty(string file)
        {
            Known().Remove("p1");
            SaveMethod.Invoke(null, null);
            Check(!File.Exists(file), "Save with nothing known deletes gamma.txt");
        }

        static void RoundTrip(string file)
        {
            ushort[][] ramp = new ushort[3][];
            for (int c = 0; c < 3; c++)
            {
                ramp[c] = new ushort[256];
                for (int i = 0; i < 256; i++) ramp[c][i] = (ushort)((i * 7919 + c * 104729) & 0xFFFF);
            }
            ramp[0][0] = 0x0000;
            ramp[2][255] = 0xFFFF;

            object entry = Activator.CreateInstance(EntryType, true);
            EntryType.GetField("Device").SetValue(entry, Device);
            EntryType.GetField("Original").SetValue(entry, MakeRamp(ramp));
            EntryType.GetField("Applied").SetValue(entry, false);
            EntryType.GetField("Percent").SetValue(entry, 42);
            Known()["p2"] = entry;
            SaveMethod.Invoke(null, null);

            Check(File.Exists(file), "round trip: Save writes gamma.txt");
            byte[] bytes = File.Exists(file) ? File.ReadAllBytes(file) : new byte[0];
            Check(bytes.Length > 0 && bytes[0] == (byte)'#', "round trip: gamma.txt starts with a # line, no BOM");

            Reset();
            Check(Gamma.IsApplied("p2"), "round trip: p2 loads back as applied");
            object loaded = Known().Contains("p2") ? Known()["p2"] : null;
            Check(loaded != null && (string)EntryType.GetField("Device").GetValue(loaded) == Device,
                  "round trip: p2's device is " + Device);
            Check(loaded != null && (int)EntryType.GetField("Percent").GetValue(loaded) == 100,
                  "round trip: p2's percent is 100");

            int same = 0;
            if (loaded != null)
            {
                ushort[][] back = Channels(loaded);
                for (int c = 0; c < 3; c++)
                    for (int i = 0; i < 256; i++)
                        if (back[c][i] == ramp[c][i]) same++;
            }
            Check(same == 768, "round trip: all 768 ramp values match (" + same + " did)");
        }

        static void RefusalsSurviveScanForKept()
        {
            // Nothing known, so RestoreExcept has nothing to restore and only
            // the refusals are in play.
            Known().Clear();
            Refused()["p3"] = Device;

            Gamma.RestoreExcept(new[] { "p3" });
            Check(Refused().Contains("p3"), "RestoreExcept keeping p3: p3's refusal survives");

            Gamma.RestoreExcept(new string[0]);
            Check(!Refused().Contains("p3"), "RestoreExcept keeping nothing: p3's refusal is gone");
        }

        static void RefusedAnswersAtOnce()
        {
            Refused()["p4"] = Device;
            Stopwatch watch = Stopwatch.StartNew();
            bool applied = Gamma.Apply("p4", Device, 50);
            watch.Stop();
            Check(!applied, "Apply on refused p4 is false");
            Check(watch.ElapsedMilliseconds < 50,
                  "Apply on refused p4 answers in under 50 ms (" + watch.ElapsedMilliseconds + " ms)");
        }

        static void ForgetRefusalsClears()
        {
            Refused()["p4"] = Device;
            Gamma.ForgetRefusals();
            Gamma.Apply("p5", Device, 50);
            Check(Refused().Count == 0, "ForgetRefusals then Apply(p5): no refusal is left (" + Refused().Count + " are)");
        }

        static void WrongMonitorNeverWritten()
        {
            const string path = "not-this-monitor";
            string device = Screen.AllScreens[0].DeviceName;

            // Restore only leaves the ramp alone when it can tell the device
            // belongs to another monitor; one whose path cannot be read would
            // have the scaled original below set on it. So that is checked
            // first, and nothing is run on such a device.
            string devicePath = (string)InterfacePathMethod.Invoke(null, new object[] { device });
            if (devicePath == null)
            {
                Check(false, "wrong monitor: " + device + " has an interface path - nothing else run");
                return;
            }

            IntPtr dc = CreateDC("DISPLAY", device, null, IntPtr.Zero);
            if (dc == IntPtr.Zero)
            {
                Check(false, "wrong monitor: " + device + " can be opened - nothing else run");
                return;
            }

            ushort[] before = new ushort[768];
            if (!GetDeviceGammaRamp(dc, before))
            {
                DeleteDC(dc);
                Check(false, "wrong monitor: " + device + "'s ramp can be read - nothing else run");
                return;
            }

            try
            {
                ushort[][] scaled = new ushort[3][];
                for (int c = 0; c < 3; c++)
                {
                    scaled[c] = new ushort[256];
                    for (int i = 0; i < 256; i++) scaled[c][i] = (ushort)(before[c * 256 + i] * 0.9);
                }

                object entry = Activator.CreateInstance(EntryType, true);
                EntryType.GetField("Device").SetValue(entry, device);
                EntryType.GetField("Original").SetValue(entry, MakeRamp(scaled));
                EntryType.GetField("Applied").SetValue(entry, true);
                Known()[path] = entry;

                Check(Gamma.Restore(path), "wrong monitor: Restore(" + path + ") on " + device + " is true");
                Check(!Known().Contains(path), "wrong monitor: the entry is forgotten");

                ushort[] after = new ushort[768];
                bool read = GetDeviceGammaRamp(dc, after);
                int same = 0;
                if (read)
                    for (int i = 0; i < 768; i++)
                        if (after[i] == before[i]) same++;
                Check(read && same == 768,
                      "wrong monitor: " + device + "'s ramp is untouched (" + (read ? same + " of 768 match" : "read-back failed") + ")");
            }
            finally
            {
                SetDeviceGammaRamp(dc, before);
                DeleteDC(dc);
            }
        }

        // ---- helpers --------------------------------------------------------

        static IDictionary Known()
        {
            return (IDictionary)KnownField.GetValue(null);
        }

        static IDictionary Refused()
        {
            return (IDictionary)RefusedField.GetValue(null);
        }

        /// <summary>Forget everything Gamma knows and that it has read the
        /// file, so the next public call loads gamma.txt afresh.</summary>
        static void Reset()
        {
            Known().Clear();
            LoadedField.SetValue(null, false);
        }

        /// <summary>A ramp whose every entry says which channel and index it
        /// is: index * 256 plus 0x11, 0x22 or 0x33 for red, green and blue.</summary>
        static ushort[][] Recognisable()
        {
            ushort[][] ramp = new ushort[3][];
            for (int c = 0; c < 3; c++)
            {
                ramp[c] = new ushort[256];
                for (int i = 0; i < 256; i++) ramp[c][i] = (ushort)(i * 256 + 0x11 * (c + 1));
            }
            return ramp;
        }

        static string Hex(ushort[][] ramp)
        {
            StringBuilder sb = new StringBuilder();
            for (int c = 0; c < 3; c++)
                foreach (ushort v in ramp[c]) sb.Append(v.ToString("X4"));
            return sb.ToString();
        }

        static object MakeRamp(ushort[][] ramp)
        {
            object r = Activator.CreateInstance(RampType);
            RampType.GetField("Red").SetValue(r, (ushort[])ramp[0].Clone());
            RampType.GetField("Green").SetValue(r, (ushort[])ramp[1].Clone());
            RampType.GetField("Blue").SetValue(r, (ushort[])ramp[2].Clone());
            return r;
        }

        static ushort[][] Channels(object entry)
        {
            object r = EntryType.GetField("Original").GetValue(entry);
            return new ushort[][] {
                (ushort[])RampType.GetField("Red").GetValue(r),
                (ushort[])RampType.GetField("Green").GetValue(r),
                (ushort[])RampType.GetField("Blue").GetValue(r)
            };
        }

        static bool SameRamp(ushort[][] a, ushort[][] b)
        {
            for (int c = 0; c < 3; c++)
            {
                if (a[c] == null || a[c].Length != 256) return false;
                for (int i = 0; i < 256; i++)
                    if (a[c][i] != b[c][i]) return false;
            }
            return true;
        }
    }
}
