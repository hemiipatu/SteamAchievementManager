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

namespace SAM.Picker
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            if (API.Steam.GetInstallPath() == Application.StartupPath)
            {
                SAM.UI.ThemedMessageBox.Show(
                    "SAM can't run from inside the Steam folder. Move it to a folder of its own and start it again.",
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            API.Client client;
            try
            {
                client = Connect();
                if (client == null)
                {
                    // Steam isn't running yet: wait for it, with the option to start it.
                    SAM.UI.Theme.Initialize();
                    using (var wait = new SteamWaitWindow(Connect))
                    {
                        Application.Run(wait);
                        client = wait.Client;
                    }
                    if (client == null)
                    {
                        return; // closed before Steam was ready
                    }
                }
            }
            catch (DllNotFoundException)
            {
                SAM.UI.ThemedMessageBox.Show(
                    "SAM couldn't load a file it needs. Reinstall SAM and try again.",
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            using (client)
            {
                Application.Run(new GamePicker(client));
            }
        }

        // A client connected to Steam, or null while Steam isn't running or signed in.
        private static API.Client Connect()
        {
            var client = new API.Client();
            try
            {
                client.Initialize(0);
                return client;
            }
            catch (API.ClientInitializeException)
            {
                client.Dispose();
                return null;
            }
        }
    }
}
