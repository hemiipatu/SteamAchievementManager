using System.Drawing;
using SAM.UI;

namespace SAM.Game
{
    // The game window's icon, embedded in the exe as a plain file under the name given in
    // SAM.Game.csproj. Each property returns a new copy.
    internal static class Resources
    {
        internal static Icon WindowIcon => Embedded.Icon("SAM.Game.Pink.ico");
    }
}
