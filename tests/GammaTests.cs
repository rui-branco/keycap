using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace Keycap.Tests
{
    /// <summary>
    /// How Keycap.Gamma keeps the original ramps in gamma.txt, driven through
    /// reflection. The file is pointed at a fresh temp folder before anything
    /// else, so the real gamma.txt is never read or written, and the only
    /// device named is one that does not exist (\\.\DISPLAY99): CreateDC fails
    /// for it, so no real display's ramp is ever read or set. Every check says
    /// PASS or FAIL and names itself, and the exit code is 0 only when they
    /// all hold.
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
        static readonly MethodInfo SaveMethod = GammaType.GetMethod("Save", Statics);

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

        // ---- helpers --------------------------------------------------------

        static IDictionary Known()
        {
            return (IDictionary)KnownField.GetValue(null);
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
