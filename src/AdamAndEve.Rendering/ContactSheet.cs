using AdamAndEve.Core;

namespace AdamAndEve.Rendering;

/// <summary>One person on a contact sheet, with the caption the core
/// wrote for them.</summary>
public sealed record SheetEntry(string Title, string Caption, HeadModel Model);

public sealed record ContactSheetOptions
{
    /// <summary>Angles to show for each person, left to right.</summary>
    public IReadOnlyList<ViewKind> Views { get; init; } =
        new[] { ViewKind.Front, ViewKind.ThreeQuarter };

    /// <summary>People per row. Two people at two angles each keeps the
    /// sheet near square and the faces large enough to judge when the
    /// whole sheet is on screen at once.</summary>
    public int Columns { get; init; } = 2;

    public int TileWidth { get; init; } = 340;

    /// <summary>Tile height; null means the 4:5 portrait the renderer
    /// uses by default.</summary>
    public int? TileHeight { get; init; }

    public string Title { get; init; } = "Adam and Eve";
    public string Subtitle { get; init; } = "";

    /// <summary>Render settings shared by every tile. Width, height and
    /// azimuth are overwritten per tile; everything else — lens,
    /// backdrop, expression, hidden meshes — is honoured, so a sheet of
    /// smiles or a sheet without hair is one flag away.</summary>
    public RenderOptions Render { get; init; } = new();

    public bool DarkPaper { get; init; } = true;
}

/// <summary>
/// Composes portraits into a labelled sheet.
///
/// The sheet exists to answer "are these people actually different, and
/// are they all plausible?" in one look, which drives two decisions.
/// Every tile uses the renderer's canonical framing, so nobody gets a
/// closer camera to hide behind; and each person carries their name and
/// the core's own description, so a face that looks wrong can be traced
/// straight back to the seed that produced it.
/// </summary>
public static class ContactSheet
{
    public static RgbaImage Compose(
        IReadOnlyList<SheetEntry> entries, ContactSheetOptions options,
        Action<string>? progress = null)
    {
        if (entries.Count == 0) throw new ArgumentException("a contact sheet needs at least one person");
        var views = options.Views.Count > 0 ? options.Views : new[] { ViewKind.Front };
        var columns = Math.Clamp(options.Columns, 1, entries.Count);
        var rows = (entries.Count + columns - 1) / columns;
        var tileWidth = Math.Max(options.TileWidth, 80);
        var tileHeight = options.TileHeight ?? (int)Math.Round(tileWidth * 1.25);

        const int margin = 36;
        const int gap = 14;
        const int blockGap = 30;
        var labelHeight = (int)Math.Round(Math.Clamp(tileWidth * 0.20, 52, 92));
        var titleHeight = options.Title.Length > 0 ? 94 : 24;

        var blockWidth = views.Count * tileWidth + (views.Count - 1) * gap;
        var width = margin * 2 + columns * blockWidth + (columns - 1) * blockGap;
        var height = titleHeight + rows * (tileHeight + labelHeight) +
                     (rows - 1) * blockGap + margin;

        var paper = options.DarkPaper
            ? (R: (byte)24, G: (byte)26, B: (byte)30)
            : (R: (byte)238, G: (byte)238, B: (byte)240);
        var ink = options.DarkPaper
            ? (R: (byte)232, G: (byte)234, B: (byte)238)
            : (R: (byte)30, G: (byte)32, B: (byte)38);
        var muted = options.DarkPaper
            ? (R: (byte)152, G: (byte)158, B: (byte)170)
            : (R: (byte)104, G: (byte)108, B: (byte)118);
        var rule = options.DarkPaper
            ? (R: (byte)58, G: (byte)62, B: (byte)70)
            : (R: (byte)204, G: (byte)206, B: (byte)212);

        var sheet = new RgbaImage(width, height);
        sheet.Fill(paper.R, paper.G, paper.B);

        if (options.Title.Length > 0)
        {
            BitmapFont.Draw(sheet, options.Title, margin, 28, 30, ink, bold: true);
            if (options.Subtitle.Length > 0)
                BitmapFont.Draw(sheet, options.Subtitle, margin, 68, 14, muted);
            sheet.FillRect(margin, titleHeight - 8, width - margin * 2, 1, rule.R, rule.G, rule.B);
        }

        // Portraits render in parallel across people; each render already
        // parallelises across scanline bands, but generation and texture
        // preparation do not, and a sheet is mostly waiting on those.
        var portraits = new RgbaImage[entries.Count, views.Count];
        var done = 0;
        Parallel.For(0, entries.Count, i =>
        {
            for (var v = 0; v < views.Count; v++)
            {
                portraits[i, v] = HeadRenderer.Render(entries[i].Model, options.Render with
                {
                    Width = tileWidth,
                    Height = tileHeight,
                    AzimuthDegrees = Views.AzimuthDegrees(views[v]),
                });
            }
            var count = Interlocked.Increment(ref done);
            progress?.Invoke($"  rendered {entries[i].Title} ({count}/{entries.Count})");
        });

        for (var i = 0; i < entries.Count; i++)
        {
            var column = i % columns;
            var row = i / columns;
            var blockX = margin + column * (blockWidth + blockGap);
            var blockY = titleHeight + row * (tileHeight + labelHeight + blockGap);

            for (var v = 0; v < views.Count; v++)
            {
                var x = blockX + v * (tileWidth + gap);
                sheet.Draw(portraits[i, v], x, blockY);
                // A hairline around each portrait keeps a dark backdrop
                // from bleeding into dark paper.
                Frame(sheet, x, blockY, tileWidth, tileHeight, rule);
                if (views.Count > 1)
                {
                    var label = Views.Name(views[v]);
                    var labelWidth = BitmapFont.Measure(label, 12);
                    BitmapFont.Draw(sheet, label, x + tileWidth - labelWidth - 8,
                        blockY + tileHeight - 20, 12,
                        (R: (byte)210, G: (byte)214, B: (byte)222));
                }
            }

            var textY = blockY + tileHeight + 12;
            BitmapFont.Draw(sheet, entries[i].Title, blockX, textY, 20, ink, bold: true);
            textY += 28;
            if (entries[i].Caption.Length > 0)
            {
                var lines = BitmapFont.Wrap(entries[i].Caption, 13, blockWidth);
                foreach (var line in lines.Take(2))
                {
                    BitmapFont.Draw(sheet, line, blockX, textY, 13, muted);
                    textY += 17;
                }
            }
        }

        return sheet;
    }

    private static void Frame(
        RgbaImage image, int x, int y, int width, int height, (byte R, byte G, byte B) colour)
    {
        image.FillRect(x - 1, y - 1, width + 2, 1, colour.R, colour.G, colour.B);
        image.FillRect(x - 1, y + height, width + 2, 1, colour.R, colour.G, colour.B);
        image.FillRect(x - 1, y, 1, height, colour.R, colour.G, colour.B);
        image.FillRect(x + width, y, 1, height, colour.R, colour.G, colour.B);
    }
}
