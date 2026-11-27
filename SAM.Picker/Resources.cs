using System.Drawing;
using SAM.UI;

namespace SAM.Picker
{
    // The picker window's icon, embedded in the exe under the name given in SAM.Picker.csproj.
    // Each property returns a new copy.
    internal static class Resources
    {
        internal static Icon WindowIcon => Embedded.Icon("SAM.Picker.SAM.ico");
    }
}
