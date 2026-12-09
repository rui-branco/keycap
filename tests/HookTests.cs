using System;
using System.Collections.Generic;
using System.Reflection;

namespace Keycap.Tests
{
    /// <summary>
    /// The modifier remapping in Keycap.Hook, driven through reflection. The
    /// hook's sink is set before anything else, so every key it would inject
    /// is written down instead of reaching the desktop. The mapping is set in
    /// memory and published only - never saved, so mapping.txt is untouched.
    /// </summary>
    static class HookTests
    {
        const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type HookType = typeof(Hook);
        static readonly MethodInfo HandleMethod = HookType.GetMethod("Handle", Statics);
        static readonly MethodInfo ReleaseAllMethod = HookType.GetMethod("ReleaseAll", Statics);
        static readonly MethodInfo PublishMethod = typeof(Mapping).GetMethod("Publish", Statics);
        static readonly FieldInfo CmdDownField = HookType.GetField("_cmdDown", Statics);
        static readonly FieldInfo OptDownField = HookType.GetField("_optDown", Statics);

        sealed class Key
        {
            public readonly string Name;
            public readonly int Vk, Sc;
            public Key(string name, int vk, int sc) { Name = name; Vk = vk; Sc = sc; }
        }

        static readonly Key LeftCommand = new Key("left Command", 0x5B, 0x5B);
        static readonly Key RightCommand = new Key("right Command", 0x5C, 0x5C);
        static readonly Key LeftOption = new Key("left Option", 0xA4, 0x38);
        static readonly Key RightOption = new Key("right Option", 0xA5, 0x38);
        static readonly Key Control = new Key("Control", 0xA2, 0x1D);
        static readonly Key AltGrCtrl = new Key("AltGr's Ctrl", 0xA2, 0x21D);
        static readonly Key Tab = new Key("Tab", 0x09, 0x0F);
        static readonly Key Backspace = new Key("Backspace", 0x08, 0x0E);
        static readonly Key Left = new Key("Left", 0x25, 0x4B);
        static readonly Key F3 = new Key("F3", 0x72, 0x3D);
        static readonly Key E = new Key("E", 0x45, 0x12);
        static readonly Key K = new Key("K", 0x4B, 0x25);

        static List<string> _sink;
        static Queue<Action> _work;
        static List<string> _errors;
        static int _passed, _failed;

        static int Main()
        {
            // First of all: from here on nothing the hook sends reaches the desktop.
            _sink = new List<string>();
            HookType.GetField("_sink", Statics).SetValue(null, _sink);
            _work = (Queue<Action>)HookType.GetField("_work", Statics).GetValue(null);

            Run("1. default mapping: left Command as Ctrl", DefaultCommand);
            Run("2. Control as Windows (the GitHub issue)", ControlAsWindows);
            Run("3. right Command as Ctrl, with Command+Backspace", RightCommandShortcut);
            Run("4. right Option as Windows", RightOptionAsWindows);
            Run("5. AltGr with right Option remapped", AltGrRemapped);
            Run("6. AltGr with only Control remapped", AltGrNotRemapped);
            Run("7. both Commands as Ctrl", BothCommands);
            Run("8. mapping changes mid-press", MappingChangesMidPress);
            Run("9. same-family mappings pass through", SameFamily);
            Run("10. no mapping leaves modifiers alone", LeftAlone);
            Run("11. Option layer: Option+Left", OptionLayer);
            Run("12. Option and right Command share Alt", SharedAlt);
            Run("13. ReleaseAll recovers held modifiers", ReleaseAllRecovery);
            Run("14. F3 while Control holds Windows", ShortcutUnderWindows);
            Run("15. phrase on right Command+K", PhraseOnRightCommand);
            Run("16. Option as Windows: tap and Option+Tab", OptionAsWindows);

            Console.WriteLine();
            Console.WriteLine((_passed + _failed) + " scenarios: " + _passed + " passed, " + _failed + " failed");
            return _failed > 0 ? 1 : 0;
        }

        // ---- scenarios ------------------------------------------------------

        static void DefaultCommand()
        {
            Map("LWin LCtrl", "LAlt LAlt");
            Down(LeftCommand, true, "A2+");
            Same("_cmdDown while held", true, CmdDown);
            Up(LeftCommand, true, "A2-");
            Same("_cmdDown after release", false, CmdDown);
        }

        static void ControlAsWindows()
        {
            Map("LCtrl LWin");
            Down(Control, true, "5B+");
            Up(Control, "5B-");

            Press(Control, true);
            Same("E down swallowed", false, Press(E, true));
            Press(E, false);
            Press(Control, false);
            Sent("Control+E", "5B+,E8+,E8-,5B-");
        }

        static void RightCommandShortcut()
        {
            Map("RWin LCtrl");
            Down(RightCommand, "A2+");
            Same("_cmdDown while held", true, CmdDown);
            Shortcut(Backspace, "A2-,2E+,2E-,A2+");
            Up(Backspace, "");
            Up(RightCommand, "A2-");
            Same("_cmdDown after release", false, CmdDown);
        }

        static void RightOptionAsWindows()
        {
            Map("RAlt LWin");
            Down(RightOption, "5B+");
            Up(RightOption, "5B-");
        }

        static void AltGrRemapped()
        {
            Map("RAlt LWin");
            Down(AltGrCtrl, true, "");
            Down(RightOption, "5B+");
            Up(AltGrCtrl, true, "");
            Up(RightOption, "5B-");
        }

        static void AltGrNotRemapped()
        {
            Map("LCtrl LWin");
            Down(AltGrCtrl, false, "");
            Down(RightOption, false, "");
            Up(AltGrCtrl, false, "");
            Up(RightOption, false, "");
        }

        static void BothCommands()
        {
            Map("LWin LCtrl", "RWin LCtrl");
            Down(LeftCommand, "A2+");
            Down(RightCommand, "A2+");
            Up(LeftCommand, "");
            Same("_cmdDown with right Command still held", true, CmdDown);
            Up(RightCommand, "A2-");
            Same("_cmdDown after both released", false, CmdDown);
        }

        static void MappingChangesMidPress()
        {
            Map("RWin LCtrl");
            Down(RightCommand, "A2+");
            Map();
            Up(RightCommand, true, "A2-");

            Down(RightCommand, false, "");
            Map("RWin LCtrl");
            Up(RightCommand, false, "");
        }

        static void SameFamily()
        {
            Map("RWin LWin");
            Down(RightCommand, false, "");
            Up(RightCommand, false, "");

            Map("LCtrl LCtrl");
            Down(Control, false, "");
            Up(Control, false, "");
        }

        static void LeftAlone()
        {
            Map();
            Down(LeftCommand, false, "");
            Same("_cmdDown while held", false, CmdDown);
            Up(LeftCommand, false, "");
            Same("_cmdDown after release", false, CmdDown);

            Down(LeftOption, false, "");
            Same("_optDown while held", false, OptDown);
            Up(LeftOption, false, "");
            Same("_optDown after release", false, OptDown);
        }

        static void OptionLayer()
        {
            Map("LAlt LAlt");
            Down(LeftOption, "A4+");
            Same("_optDown while held", true, OptDown);
            Shortcut(Left, "E8+,E8-,A4-,11+,25+,25-,11-");
            Up(Left, "");
            Up(LeftOption, "");
        }

        static void SharedAlt()
        {
            Map("LAlt LAlt", "RWin LAlt");
            Down(LeftOption, "A4+");
            Down(RightCommand, "A4+");
            Up(LeftOption, "");
            Up(RightCommand, "A4-");
        }

        static void ReleaseAllRecovery()
        {
            Map("RWin LCtrl", "RAlt LWin");
            Press(RightCommand, true);
            Press(RightOption, true);
            Sent("both down", "A2+,5B+");

            ReleaseAllMethod.Invoke(null, null);
            SentIncludes("ReleaseAll", "A2-", "5B-", "E8+", "E8-");
            Same("_cmdDown after ReleaseAll", false, CmdDown);

            // The physical releases arrive after the keys were already let go.
            Up(RightCommand, true, "");
            Up(RightOption, true, "");
        }

        static void ShortcutUnderWindows()
        {
            Map("LCtrl LWin");
            Down(Control, "5B+");
            Shortcut(F3, "E8+,E8-,5B-,5B+,09+,09-,5B-,5B+");
            Up(F3, "");
            Up(Control, "E8+,E8-,5B-");
        }

        static void PhraseOnRightCommand()
        {
            Map("RWin LCtrl");
            MapPhrase(1, 0x4B, "hi");
            Down(RightCommand, "A2+");
            Shortcut(K, "A2-,U+h,U-h,U+i,U-i,A2+");
            Up(K, "");
            Up(RightCommand, "A2-");
        }

        static void OptionAsWindows()
        {
            Map("LAlt LWin");
            Press(LeftOption, true);
            Press(LeftOption, false);
            Sent("Option tapped alone", "5B+,5B-");

            Press(LeftOption, true);
            Press(Tab, true);
            Sent("Option down, Tab down", "A4+,09+,09-");
            Up(Tab, "");
            Up(LeftOption, "A4-");
        }

        // ---- driving the hook -----------------------------------------------

        static void Run(string name, Action scenario)
        {
            _errors = new List<string>();
            try
            {
                Map();
                ReleaseAllMethod.Invoke(null, null);
                _sink.Clear();
                lock (_work) _work.Clear();
                scenario();
            }
            catch (Exception ex)
            {
                Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                _errors.Add("threw " + inner.GetType().Name + ": " + inner.Message);
            }

            if (_errors.Count == 0)
            {
                _passed++;
                Console.WriteLine("PASS  " + name);
                return;
            }
            _failed++;
            Console.WriteLine("FAIL  " + name);
            foreach (string e in _errors) Console.WriteLine("        " + e);
        }

        /// <summary>The mapping the hook reads, as "src dst" pairs like the
        /// file's mod lines. Published only - Save would write mapping.txt.</summary>
        static void Map(params string[] mods)
        {
            Mapping.Mods.Clear();
            Mapping.Phrases.Clear();
            foreach (string m in mods)
            {
                string[] p = m.Split(' ');
                Mapping.Mod mod = new Mapping.Mod();
                mod.Src = p[0];
                mod.Dst = p[1];
                Mapping.Mods.Add(mod);
            }
            PublishMethod.Invoke(null, null);
        }

        static void MapPhrase(int mods, int vk, string text)
        {
            Mapping.Phrase p = new Mapping.Phrase();
            p.Mods = mods;
            p.Vk = vk;
            p.Text = text;
            Mapping.Phrases.Add(p);
            PublishMethod.Invoke(null, null);
        }

        /// <summary>One physical key event. True when the hook swallowed it.</summary>
        static bool Press(Key key, bool down)
        {
            return (bool)HandleMethod.Invoke(null, new object[] { key.Vk, key.Sc, down });
        }

        static void Down(Key key, string sent) { Step(key, true, null, sent); }
        static void Down(Key key, bool swallowed, string sent) { Step(key, true, swallowed, sent); }
        static void Up(Key key, string sent) { Step(key, false, null, sent); }
        static void Up(Key key, bool swallowed, string sent) { Step(key, false, swallowed, sent); }

        static void Step(Key key, bool down, bool? swallowed, string sent)
        {
            string step = key.Name + (down ? " down" : " up");
            bool got = Press(key, down);
            if (swallowed.HasValue) Same(step + " swallowed", swallowed.Value, got);
            Sent(step, sent);
        }

        /// <summary>A key whose shortcut runs through Bare: swallowed, and what
        /// it sends only goes out once the queued work has run.</summary>
        static void Shortcut(Key key, string sent)
        {
            Same(key.Name + " down swallowed", true, Press(key, true));
            Drain();
            Sent(key.Name + " down, queued work run", sent);
        }

        /// <summary>Run what Bare queued for the injection thread, here and now.</summary>
        static void Drain()
        {
            for (; ; )
            {
                Action act;
                lock (_work)
                {
                    if (_work.Count == 0) return;
                    act = _work.Dequeue();
                }
                act();
            }
        }

        static bool CmdDown { get { return (bool)CmdDownField.GetValue(null); } }
        static bool OptDown { get { return (bool)OptDownField.GetValue(null); } }

        // ---- checking -------------------------------------------------------

        /// <summary>What went out since the last check, which then starts afresh.</summary>
        static void Sent(string step, string expected)
        {
            string actual = string.Join(",", _sink);
            _sink.Clear();
            Same(step + " sent", expected, actual);
        }

        static void SentIncludes(string step, params string[] keys)
        {
            string actual = string.Join(",", _sink);
            foreach (string k in keys)
                if (!_sink.Contains(k))
                    _errors.Add(step + " sent: expected to include " + k + ", actual \"" + actual + "\"");
            _sink.Clear();
        }

        static void Same(string what, object expected, object actual)
        {
            if (Equals(expected, actual)) return;
            _errors.Add(what + ": expected " + Show(expected) + ", actual " + Show(actual));
        }

        static string Show(object value)
        {
            return value is string ? "\"" + value + "\"" : value.ToString();
        }
    }
}
