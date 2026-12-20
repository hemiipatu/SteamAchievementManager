using System;
using System.Windows.Forms;
using System.Windows.Forms.Automation;

namespace SAM.UI
{
    // Tells a screen reader about something that happened without moving focus, such as
    // "3 changes committed". Silent where Windows or the screen reader can't do it.
    internal static class Announce
    {
        public static void Polite(Control control, string message) =>
            Raise(control, message, AutomationNotificationProcessing.MostRecent);

        public static void Important(Control control, string message) =>
            Raise(control, message, AutomationNotificationProcessing.ImportantMostRecent);

        private static void Raise(Control control, string message, AutomationNotificationProcessing processing)
        {
            if (control == null || control.IsDisposed || control.IsHandleCreated == false || string.IsNullOrEmpty(message))
            {
                return;
            }
            try
            {
                control.AccessibilityObject.RaiseAutomationNotification(AutomationNotificationKind.Other, processing, message);
            }
            catch (Exception e) when (e is InvalidOperationException || e is NotSupportedException || e is System.Runtime.InteropServices.COMException)
            {
                // No UI Automation notifications here (older Windows): nothing to announce with.
            }
        }
    }
}
