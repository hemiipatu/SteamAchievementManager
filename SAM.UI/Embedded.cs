using System;
using System.Drawing;
using System.IO;

namespace SAM.UI
{
    // Images and icons built into the executable as plain embedded files (see the
    // EmbeddedResource items in SAM.Game.csproj and SAM.Picker.csproj). Reading them needs only
    // .NET Framework itself, unlike .resx images, which need System.Resources.Extensions and its
    // helper libraries next to the exe when built with the dotnet SDK.
    internal static class Embedded
    {
        private static Stream Open(string name) =>
            typeof(Embedded).Assembly.GetManifestResourceStream(name) ??
            throw new FileNotFoundException("Missing embedded resource.", name);

        // A new bitmap on every call, as the generated resource properties returned: callers may
        // dispose or modify it.
        public static Bitmap Bitmap(string name)
        {
            using (var stream = Open(name))
            using (var image = new Bitmap(stream))
            {
                return new Bitmap(image); // detached from the stream, which GDI+ would otherwise keep using
            }
        }

        public static Icon Icon(string name)
        {
            using (var stream = Open(name))
            {
                return new Icon(stream); // reads the whole icon into memory
            }
        }
    }
}
