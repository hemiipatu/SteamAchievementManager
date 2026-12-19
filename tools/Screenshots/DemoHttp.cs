using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SAM.Screenshots
{
    // Stands in for the network: SAM's one HttpClient (SAM.UI.Http.Client) is pointed at this
    // handler, which answers every request itself. It serves the game list, draws made-up game
    // art and achievement icons, and says 404 for everything else (including the art of games
    // that have none, so they keep their letter tiles). Nothing leaves the machine.
    internal sealed class DemoHttp : HttpMessageHandler
    {
        private static readonly Regex Capsule = new(@"/store_item_assets/steam/apps/(\d+)/capsule_184x69\.jpg$", RegexOptions.Compiled);
        private static readonly Regex Icon = new(@"/steamcommunity/public/images/apps/(\d+)/([^/]+)$", RegexOptions.Compiled);

        public static void Install()
        {
            var field = typeof(SAM.UI.Http).GetField("Client", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            field.SetValue(null, new HttpClient(new DemoHttp()));
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri;
            byte[] body = null;
            string type = "image/png";

            if (uri.Host == "gib.me" && uri.AbsolutePath == "/sam/games.xml")
            {
                body = Encoding.UTF8.GetBytes(GameList());
                type = "text/xml";
            }
            else if (uri.Host == "steamcommunity.com" &&
                     uri.AbsolutePath.TrimEnd('/') == "/profiles/" + DemoData.SourcePlayer.ToString(CultureInfo.InvariantCulture))
            {
                body = Encoding.UTF8.GetBytes(
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<profile><steamID64>" +
                    DemoData.SourcePlayer.ToString(CultureInfo.InvariantCulture) + "</steamID64><steamID><![CDATA[" +
                    DemoData.SourcePlayerName + "]]></steamID></profile>\n");
                type = "text/xml";
            }
            else if (Capsule.Match(Uri.UnescapeDataString(uri.AbsolutePath)) is { Success: true } capsule)
            {
                var game = DemoData.Find(uint.Parse(capsule.Groups[1].Value, CultureInfo.InvariantCulture));
                if (game != null && game.HasArt == true)
                {
                    body = Png(Art(game));
                }
            }
            else if (Icon.Match(Uri.UnescapeDataString(uri.AbsolutePath)) is { Success: true } icon)
            {
                var achievement = DemoData.AchievementForIcon(icon.Groups[2].Value);
                if (achievement != null)
                {
                    body = Png(AchievementIcon(achievement, icon.Groups[2].Value.Contains("_gray")));
                }
            }

            var response = new HttpResponseMessage(body != null ? HttpStatusCode.OK : HttpStatusCode.NotFound)
            {
                RequestMessage = request,
            };
            if (body != null)
            {
                response.Content = new ByteArrayContent(body);
                response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(type);
            }
            return Task.FromResult(response);
        }

        private static string GameList()
        {
            var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<games>\n");
            foreach (var game in DemoData.Games)
            {
                xml.AppendFormat(CultureInfo.InvariantCulture, "  <game type=\"{0}\">{1}</game>\n", game.Type, game.Id);
            }
            return xml.Append("</games>\n").ToString();
        }

        private static byte[] Png(Bitmap bitmap)
        {
            using (bitmap)
            using (var stream = new MemoryStream())
            {
                bitmap.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            }
        }

        // Made-up capsule art: a two-tone gradient, a few soft shapes and the game's name.
        private static Bitmap Art(DemoData.Game game)
        {
            const int width = 368, height = 138; // twice the capsule size, scaled down by SAM
            var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var rect = new Rectangle(0, 0, width, height);
                using (var back = new LinearGradientBrush(rect, Hsl(game.Hue, 0.55, 0.42), Hsl(game.Hue + 35, 0.6, 0.18), 30f))
                {
                    g.FillRectangle(back, rect);
                }

                var random = new Random((int)game.Id);
                for (int i = 0; i < 4; i++)
                {
                    int size = random.Next(70, 190);
                    using (var shape = new SolidBrush(Color.FromArgb(38, Hsl(game.Hue + random.Next(-20, 60), 0.7, 0.75))))
                    {
                        g.FillEllipse(shape, random.Next(-40, width), random.Next(-60, height), size, size);
                    }
                }

                // A hill line along the bottom, so each card reads as a picture.
                using (var hills = new GraphicsPath())
                using (var hillBrush = new SolidBrush(Color.FromArgb(90, Hsl(game.Hue + 20, 0.5, 0.08))))
                {
                    hills.AddBezier(0, height * 0.78f, width * 0.3f, height * 0.55f, width * 0.6f, height * 0.95f, width, height * 0.7f);
                    hills.AddLine(width, height * 0.7f, width, height);
                    hills.AddLine(width, height, 0, height);
                    hills.CloseFigure();
                    g.FillPath(hillBrush, hills);
                }

                using (var font = new Font("Segoe UI Semibold", 25f, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var shadow = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                using (var text = new SolidBrush(Color.FromArgb(245, 255, 255, 255)))
                using (var format = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisWord })
                {
                    var area = new RectangleF(18, 10, width - 36, height - 22);
                    g.DrawString(game.Name, font, shadow, new RectangleF(area.X + 1.5f, area.Y + 1.5f, area.Width, area.Height), format);
                    g.DrawString(game.Name, font, text, area, format);
                }
            }
            return bitmap;
        }

        // Made-up achievement icon: a coloured tile with a symbol; grey when locked.
        private static Bitmap AchievementIcon(DemoData.Achievement achievement, bool locked)
        {
            const int size = 64;
            var bitmap = new Bitmap(size, size, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var rect = new Rectangle(0, 0, size, size);
                double saturation = locked ? 0.0 : 0.6;
                using (var back = new LinearGradientBrush(rect, Hsl(achievement.Hue, saturation, locked ? 0.42 : 0.5), Hsl(achievement.Hue + 30, saturation, locked ? 0.22 : 0.25), 45f))
                {
                    g.FillRectangle(back, rect);
                }
                using (var ring = new Pen(Color.FromArgb(locked ? 70 : 110, 255, 255, 255), 3f))
                {
                    g.DrawEllipse(ring, 9, 9, size - 18, size - 18);
                }
                using (var font = new Font("Segoe UI", 24f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var text = new SolidBrush(Color.FromArgb(locked ? 150 : 240, 255, 255, 255)))
                using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(achievement.Symbol, font, text, new RectangleF(0, 1, size, size), format);
                }
            }
            return bitmap;
        }

        private static Color Hsl(double hue, double saturation, double lightness)
        {
            hue = ((hue % 360) + 360) % 360 / 360.0;
            double q = lightness < 0.5 ? lightness * (1 + saturation) : lightness + saturation - (lightness * saturation);
            double p = (2 * lightness) - q;
            double Channel(double t)
            {
                t = t < 0 ? t + 1 : t > 1 ? t - 1 : t;
                if (t < 1.0 / 6) return p + ((q - p) * 6 * t);
                if (t < 0.5) return q;
                if (t < 2.0 / 3) return p + ((q - p) * ((2.0 / 3) - t) * 6);
                return p;
            }
            int C(double v) => (int)Math.Round(Math.Max(0, Math.Min(1, v)) * 255);
            return Color.FromArgb(C(Channel(hue + (1.0 / 3))), C(Channel(hue)), C(Channel(hue - (1.0 / 3))));
        }
    }
}
