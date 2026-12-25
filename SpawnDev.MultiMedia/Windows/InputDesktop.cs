using System.Runtime.InteropServices;

namespace SpawnDev.MultiMedia.Windows
{
    /// <summary>Which desktop is on the screen: the one this program's windows are on, or the locked screen or an administrator's prompt, which have desktops of their own.</summary>
    internal static partial class InputDesktop
    {
        /// <summary>
        /// False while another desktop is on the screen. Asking costs next to nothing, and opening a screen capture a tenth of a second of the processor's time
        /// (measured on an i7-4770 with an RTX 2060), too much to try it again and again for as long as a screen is locked.
        /// </summary>
        public static bool IsOurs()
        {
            // Not ours to open: the locked screen, an administrator's prompt, or a session nobody is connected to
            var input = OpenInputDesktop(0, 0, DESKTOP_READOBJECTS);
            if (input == IntPtr.Zero) return false;
            try { return Name(input) == Name(GetThreadDesktop(GetCurrentThreadId())); }
            finally { CloseDesktop(input); }
        }

        private static unsafe string Name(IntPtr desktop)
        {
            const int Length = 256; char* name = stackalloc char[Length];
            return GetUserObjectInformationW(desktop, UOI_NAME, (IntPtr)name, (Length - 1) * sizeof(char), out _) != 0 ? new string(name) : "";
        }

        private const uint DESKTOP_READOBJECTS = 1;
        private const int UOI_NAME = 2;

        [LibraryImport("user32.dll")] private static partial IntPtr OpenInputDesktop(uint dwFlags, int fInherit, uint dwDesiredAccess);
        [LibraryImport("user32.dll")] private static partial int CloseDesktop(IntPtr hDesktop);
        [LibraryImport("user32.dll")] private static partial IntPtr GetThreadDesktop(uint dwThreadId);
        [LibraryImport("user32.dll")] private static partial int GetUserObjectInformationW(IntPtr hObj, int nIndex, IntPtr pvInfo, uint nLength, out uint lpnLengthNeeded);
        [LibraryImport("kernel32.dll")] private static partial uint GetCurrentThreadId();
    }
}
