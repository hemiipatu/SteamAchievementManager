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
using System.Net;
using System.Net.Http;

namespace SAM.UI
{
    internal static class Http
    {
        // One shared client: reuses connections across all downloads (game list, logos, icons,
        // schedule sources) and has a real timeout, unlike WebClient (deprecated, no timeout, one connection per instance).
        public static readonly HttpClient Client = Create();

        private static HttpClient Create()
        {
            // Allow several concurrent downloads to the same CDN host (.NET Framework defaults to 2).
            if (ServicePointManager.DefaultConnectionLimit < 8)
            {
                ServicePointManager.DefaultConnectionLimit = 8;
            }

            return new HttpClient(new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            })
            {
                Timeout = TimeSpan.FromSeconds(30),
                MaxResponseContentBufferSize = 32 * 1024 * 1024, // the biggest download, the game list, is about 2 MB
            };
        }
    }
}
