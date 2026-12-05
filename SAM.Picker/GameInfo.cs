/* Copyright (c) 2024 Rick (rick 'at' gibbed 'dot' us)
 *
 * This software is provided 'as-is', without any express or implied
 * warranty. In no event will the authors be held liable for any damages
 * arising from the use of this software.
 *
 * Permission is granted to anyone to use this software for any purpose,
 * including commercial applications, and to alter it and redistribute it
 * freely, subject to the following restrictions:
 *
 * 1. The origin of this software must not be misrepresented; you must not
 *    claim that you wrote the original software. If you use this software
 *    in a product, an acknowledgment in the product documentation would
 *    be appreciated but is not required.
 *
 * 2. Altered source versions must be plainly marked as such, and must not
 *    be misrepresented as being the original software.
 *
 * 3. This notice may not be removed or altered from any source
 *    distribution.
 */

using System.Globalization;
using System.Windows.Forms;

namespace SAM.Picker
{
    internal class GameInfo
    {
        private string _Name;

        public readonly uint Id;
        public readonly string Type;
        public int ImageIndex;

        public string Name
        {
            get => this._Name;
            set => this._Name = value ?? "App " + this.Id.ToString(CultureInfo.InvariantCulture);
        }

        // The logo's addresses, best first (see LogoCache), resolved once; ImageUrl is the first,
        // and names the logo in the picker's bookkeeping. Null until resolved.
        public string ImageUrl;
        public string[] ImageUrls;

        // Achievement progress from the local caches, or null when it isn't known.
        public SAM.UI.GameProgress? Progress;

        // Position in the currently displayed (filtered) list, or -1 when not shown.
        public int FilteredIndex = -1;

        public GameInfo(uint id, string type)
        {
            this.Id = id;
            this.Type = type;
            this.Name = null;
            this.ImageIndex = 0;
            this.ImageUrl = null;
            this.ImageUrls = null;
        }
    }
}
