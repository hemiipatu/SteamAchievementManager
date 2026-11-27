using System.Drawing;
using SAM.UI;

namespace SAM.Game
{
    // The schedule window's icon (Fugue Icons) and the game window's icon, embedded in the exe as
    // plain files under the names given in SAM.Game.csproj. Each property returns a new copy.
    internal static class Resources
    {
        internal static Bitmap Schedule => Embedded.Bitmap("SAM.Game.clock--arrow.png");

        internal static Icon WindowIcon => Embedded.Icon("SAM.Game.Pink.ico");
    }
}
