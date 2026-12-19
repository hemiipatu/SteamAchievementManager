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

using System;
using System.Windows.Forms;

namespace SAM.Game.Stats
{
    internal class AchievementInfo
    {
        public string Id;
        public bool IsAchieved;

        // The state ticked in the list, kept here so it survives the filters rebuilding the list.
        // It differs from IsAchieved while a change is waiting for Commit changes.
        public bool Wanted;
        public DateTime? UnlockTime;
        public int Permission;
        public int GroupId;
        public bool IsArchived;
        public bool CanUnlock = true;
        public string IconNormal;
        public string IconLocked;
        public string Name;
        public string Description;
        public ListViewItem Item;

        // Index of this achievement's icon in the manager's image list (0 = blank placeholder).
        // Kept here as well as on the row item, which is not attached to a ListView any more.
        public int IconImageIndex = -1;

        #region public int ImageIndex;
        public int ImageIndex
        {
            get => this.IconImageIndex;
            set
            {
                this.IconImageIndex = value;
                if (this.Item != null)
                {
                    this.Item.ImageIndex = value;
                }
            }
        }
        #endregion
    }
}
