using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace StorageCleaner.App
{
    public static class Win11WindowChrome
    {
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaWindowCornerPreference = 33;
        private const int DwmwaCaptionColor = 35;
        private const int DwmwaTextColor = 36;
        private const int DwmwcpRound = 2;

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyLightTheme(Window window)
        {
            if (window == null) return;

            window.SourceInitialized += delegate
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(window).Handle;
                    if (hwnd == IntPtr.Zero) return;

                    int darkMode = 0;
                    DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));

                    int cornerPref = DwmwcpRound;
                    DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref cornerPref, sizeof(int));

                    // Match Windows 11 light shell #F3F3F3 (COLORREF 0x00BBGGRR).
                    int captionColor = 0x00F3F3F3;
                    DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref captionColor, sizeof(int));

                    int textColor = 0x001A1A1A;
                    DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref textColor, sizeof(int));
                }
                catch
                {
                    // Gracefully ignore on older Windows 10 builds where Win11 DWM attributes are unsupported.
                }
            };
        }
    }
}
