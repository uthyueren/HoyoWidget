using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace HoyoWidget.UI
{
    /// <summary>One system-wide keyboard shortcut (RegisterHotKey) that works whichever app is in front.</summary>
    public sealed class HotkeyManager : IDisposable
    {
        public const int ModAlt = 0x1, ModCtrl = 0x2, ModShift = 0x4, ModWin = 0x8;
        private const int ModNoRepeat = 0x4000;
        private const int WmHotkey = 0x0312;
        private const int Id = 0x4857; // "HW"

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly HwndSource _source;
        private bool _registered;

        public HotkeyManager()
        {
            // A message-only window just to receive WM_HOTKEY.
            _source = new HwndSource(new HwndSourceParameters("HoyoWidgetHotkey") { ParentWindow = new IntPtr(-3), Width = 0, Height = 0 });
            _source.AddHook(WndProc);
        }

        public event Action? Pressed;

        /// <summary>Registers the shortcut, replacing any previous one. False if another app already uses it.</summary>
        public bool Register(int modifiers, int key)
        {
            Unregister();
            if (key == 0 || modifiers == 0) return false;
            _registered = RegisterHotKey(_source.Handle, Id, (uint)(modifiers | ModNoRepeat), (uint)key);
            return _registered;
        }

        public void Unregister()
        {
            if (_registered) UnregisterHotKey(_source.Handle, Id);
            _registered = false;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmHotkey && wParam.ToInt32() == Id)
            {
                Pressed?.Invoke();
                handled = true;
            }
            return IntPtr.Zero;
        }

        /// <summary>"Ctrl + Alt + H" style text for a shortcut.</summary>
        public static string Describe(int modifiers, int key)
        {
            var parts = new System.Collections.Generic.List<string>();
            if ((modifiers & ModCtrl) != 0) parts.Add("Ctrl");
            if ((modifiers & ModAlt) != 0) parts.Add("Alt");
            if ((modifiers & ModShift) != 0) parts.Add("Shift");
            if ((modifiers & ModWin) != 0) parts.Add("Win");
            if (key != 0)
            {
                var k = System.Windows.Input.KeyInterop.KeyFromVirtualKey(key);
                var name = k.ToString();
                if (name.Length == 2 && name[0] == 'D' && char.IsDigit(name[1])) name = name.Substring(1); // D1 -> 1
                parts.Add(name);
            }
            return string.Join(" + ", parts);
        }

        public void Dispose()
        {
            Unregister();
            _source.RemoveHook(WndProc);
            _source.Dispose();
        }
    }
}
