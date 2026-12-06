using System;
using System.Runtime.InteropServices;
using System.Text;

namespace FH_Bingo
{
    /// <summary>Copies only the seed to the Windows clipboard; no files or network access.</summary>
    internal static class SeedClipboard
    {
        private const uint CfUnicodeText = 13;
        private const uint GmemMoveable = 0x0002;

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool CloseClipboard();
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool EmptyClipboard();
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetClipboardData(uint format, IntPtr memory);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalFree(IntPtr memory);

        public static bool TryCopy(uint seed)
        {
            if (!OperatingSystem.IsWindows()) return false;
            IntPtr memory = IntPtr.Zero;
            bool clipboardOpen = false;
            try
            {
                byte[] text = Encoding.Unicode.GetBytes(seed.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\0");
                memory = GlobalAlloc(GmemMoveable, (UIntPtr)text.Length);
                if (memory == IntPtr.Zero) return false;
                IntPtr pointer = GlobalLock(memory);
                if (pointer == IntPtr.Zero) return false;
                try { Marshal.Copy(text, 0, pointer, text.Length); }
                finally { GlobalUnlock(memory); }

                IntPtr window = GetActiveWindow();
                if (window == IntPtr.Zero) return false;
                clipboardOpen = OpenClipboard(window);
                if (!clipboardOpen || !EmptyClipboard()) return false;
                if (SetClipboardData(CfUnicodeText, memory) == IntPtr.Zero) return false;
                memory = IntPtr.Zero; // Ownership transferred to Windows.
                return true;
            }
            catch (Exception)
            {
                return false;
            }
            finally
            {
                if (clipboardOpen) CloseClipboard();
                if (memory != IntPtr.Zero) GlobalFree(memory);
            }
        }
    }
}
