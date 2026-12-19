using System;
using System.ComponentModel;
using System.Diagnostics;

namespace SAM.UI
{
    internal static class Browser
    {
        // Opens a web page in the default browser; false when Windows could not.
        public static bool TryOpen(string url)
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }))
                {
                }
                return true;
            }
            catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
            {
                return false;
            }
        }
    }
}
