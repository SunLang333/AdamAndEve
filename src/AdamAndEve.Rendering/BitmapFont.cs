namespace AdamAndEve.Rendering;

/// <summary>
/// A small embedded 5x7 font, because the contact sheet needs labels
/// and the project takes no external packages — there is no font file
/// to load and no text stack in the BCL on Linux.
///
/// Glyphs are drawn into a supersampled coverage mask and filtered
/// down, so the labels get properly antialiased edges at any size
/// instead of the staircase a naive scaled bitmap would show. Unknown
/// characters become a hollow box rather than vanishing, which makes a
/// missing glyph obvious instead of quietly eating a name.
/// </summary>
internal static class BitmapFont
{
    private const int GlyphWidth = 5;
    private const int GlyphHeight = 7;
    private const int Advance = 6;

    /// <summary>Width in pixels of <paramref name="text"/> at a cap
    /// height of <paramref name="size"/> pixels.</summary>
    public static double Measure(string text, double size)
    {
        if (text.Length == 0) return 0;
        var scale = size / GlyphHeight;
        return (text.Length * Advance - (Advance - GlyphWidth)) * scale;
    }

    public static void Draw(
        RgbaImage image, string text, double x, double y, double size,
        (byte R, byte G, byte B) colour, bool bold = false)
    {
        if (text.Length == 0) return;
        var scale = size / GlyphHeight;
        const int super = 4;
        var width = (int)Math.Ceiling(Measure(text, size)) + 2;
        var height = (int)Math.Ceiling(size) + 2;
        var hiWidth = width * super;
        var hiHeight = height * super;
        var mask = new bool[hiWidth * hiHeight];
        var embolden = bold ? scale * super * 0.42 : 0;

        for (var index = 0; index < text.Length; index++)
        {
            var glyph = Glyphs.TryGetValue(text[index], out var found) ? found : Glyphs['\uFFFD'];
            for (var row = 0; row < GlyphHeight; row++)
            for (var column = 0; column < GlyphWidth; column++)
            {
                if (glyph[row * GlyphWidth + column] != '#') continue;
                var left = (index * Advance + column) * scale * super;
                var top = row * scale * super;
                var right = left + scale * super + embolden;
                var bottom = top + scale * super;
                for (var py = Math.Max((int)Math.Floor(top), 0);
                     py < Math.Min((int)Math.Ceiling(bottom), hiHeight); py++)
                for (var px = Math.Max((int)Math.Floor(left), 0);
                     px < Math.Min((int)Math.Ceiling(right), hiWidth); px++)
                    mask[py * hiWidth + px] = true;
            }
        }

        var originX = (int)Math.Round(x);
        var originY = (int)Math.Round(y);
        for (var py = 0; py < height; py++)
        for (var px = 0; px < width; px++)
        {
            var covered = 0;
            for (var sy = 0; sy < super; sy++)
            for (var sx = 0; sx < super; sx++)
                if (mask[(py * super + sy) * hiWidth + px * super + sx]) covered++;
            if (covered == 0) continue;
            var tx = originX + px;
            var ty = originY + py;
            if ((uint)tx >= (uint)image.Width || (uint)ty >= (uint)image.Height) continue;
            var alpha = covered / (double)(super * super);
            var i = (ty * image.Width + tx) * 4;
            image.Pixels[i] = Blend(image.Pixels[i], colour.R, alpha);
            image.Pixels[i + 1] = Blend(image.Pixels[i + 1], colour.G, alpha);
            image.Pixels[i + 2] = Blend(image.Pixels[i + 2], colour.B, alpha);
            image.Pixels[i + 3] = 255;
        }
    }

    private static byte Blend(byte destination, byte source, double alpha) =>
        (byte)Math.Clamp(Math.Round(destination * (1 - alpha) + source * alpha), 0, 255);

    /// <summary>Greedy word wrap to a pixel width, breaking words that
    /// are longer than a whole line rather than letting them run off the
    /// sheet.</summary>
    public static List<string> Wrap(string text, double size, double maxWidth)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            var current = "";
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = current.Length == 0 ? word : current + " " + word;
                if (Measure(candidate, size) <= maxWidth)
                {
                    current = candidate;
                    continue;
                }
                if (current.Length > 0) lines.Add(current);
                current = word;
                while (Measure(current, size) > maxWidth && current.Length > 1)
                {
                    var take = current.Length - 1;
                    while (take > 1 && Measure(current[..take], size) > maxWidth) take--;
                    lines.Add(current[..take]);
                    current = current[take..];
                }
            }
            if (current.Length > 0) lines.Add(current);
        }
        return lines;
    }

    private static string G(params string[] rows) => string.Concat(rows);

    private static readonly Dictionary<char, string> Glyphs = new()
    {
        [' '] = G("     ", "     ", "     ", "     ", "     ", "     ", "     "),
        ['\uFFFD'] = G("#####", "#   #", "#   #", "#   #", "#   #", "#   #", "#####"),
        ['A'] = G(" ### ", "#   #", "#   #", "#####", "#   #", "#   #", "#   #"),
        ['B'] = G("#### ", "#   #", "#   #", "#### ", "#   #", "#   #", "#### "),
        ['C'] = G(" ####", "#    ", "#    ", "#    ", "#    ", "#    ", " ####"),
        ['D'] = G("#### ", "#   #", "#   #", "#   #", "#   #", "#   #", "#### "),
        ['E'] = G("#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#####"),
        ['F'] = G("#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#    "),
        ['G'] = G(" ####", "#    ", "#    ", "#  ##", "#   #", "#   #", " ### "),
        ['H'] = G("#   #", "#   #", "#   #", "#####", "#   #", "#   #", "#   #"),
        ['I'] = G(" ### ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", " ### "),
        ['J'] = G("  ###", "    #", "    #", "    #", "    #", "#   #", " ### "),
        ['K'] = G("#   #", "#  # ", "# #  ", "##   ", "# #  ", "#  # ", "#   #"),
        ['L'] = G("#    ", "#    ", "#    ", "#    ", "#    ", "#    ", "#####"),
        ['M'] = G("#   #", "## ##", "# # #", "# # #", "#   #", "#   #", "#   #"),
        ['N'] = G("#   #", "##  #", "##  #", "# # #", "#  ##", "#  ##", "#   #"),
        ['O'] = G(" ### ", "#   #", "#   #", "#   #", "#   #", "#   #", " ### "),
        ['P'] = G("#### ", "#   #", "#   #", "#### ", "#    ", "#    ", "#    "),
        ['Q'] = G(" ### ", "#   #", "#   #", "#   #", "# # #", "#  # ", " ## #"),
        ['R'] = G("#### ", "#   #", "#   #", "#### ", "# #  ", "#  # ", "#   #"),
        ['S'] = G(" ####", "#    ", "#    ", " ### ", "    #", "    #", "#### "),
        ['T'] = G("#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  "),
        ['U'] = G("#   #", "#   #", "#   #", "#   #", "#   #", "#   #", " ### "),
        ['V'] = G("#   #", "#   #", "#   #", "#   #", "#   #", " # # ", "  #  "),
        ['W'] = G("#   #", "#   #", "#   #", "# # #", "# # #", "## ##", "#   #"),
        ['X'] = G("#   #", " # # ", "  #  ", "  #  ", "  #  ", " # # ", "#   #"),
        ['Y'] = G("#   #", "#   #", " # # ", "  #  ", "  #  ", "  #  ", "  #  "),
        ['Z'] = G("#####", "    #", "   # ", "  #  ", " #   ", "#    ", "#####"),
        ['a'] = G("     ", "     ", " ####", "    #", " ####", "#   #", " ####"),
        ['b'] = G("#    ", "#    ", "#### ", "#   #", "#   #", "#   #", "#### "),
        ['c'] = G("     ", "     ", " ####", "#    ", "#    ", "#    ", " ####"),
        ['d'] = G("    #", "    #", " ####", "#   #", "#   #", "#   #", " ####"),
        ['e'] = G("     ", "     ", " ### ", "#   #", "#####", "#    ", " ####"),
        ['f'] = G("  ## ", " #   ", " #   ", "#### ", " #   ", " #   ", " #   "),
        ['g'] = G("     ", " ####", "#   #", "#   #", " ####", "    #", " ### "),
        ['h'] = G("#    ", "#    ", "#### ", "#   #", "#   #", "#   #", "#   #"),
        ['i'] = G("  #  ", "     ", " ##  ", "  #  ", "  #  ", "  #  ", " ### "),
        ['j'] = G("   # ", "     ", "  ## ", "   # ", "   # ", "   # ", " ##  "),
        ['k'] = G("#    ", "#    ", "#  # ", "# #  ", "##   ", "# #  ", "#  # "),
        ['l'] = G(" ##  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", " ### "),
        ['m'] = G("     ", "     ", "## # ", "# # #", "# # #", "# # #", "# # #"),
        ['n'] = G("     ", "     ", "#### ", "#   #", "#   #", "#   #", "#   #"),
        ['o'] = G("     ", "     ", " ### ", "#   #", "#   #", "#   #", " ### "),
        ['p'] = G("     ", "     ", "#### ", "#   #", "#### ", "#    ", "#    "),
        ['q'] = G("     ", "     ", " ####", "#   #", " ####", "    #", "    #"),
        ['r'] = G("     ", "     ", "# ## ", "##   ", "#    ", "#    ", "#    "),
        ['s'] = G("     ", "     ", " ####", "#    ", " ### ", "    #", "#### "),
        ['t'] = G(" #   ", " #   ", "#### ", " #   ", " #   ", " #   ", "  ## "),
        ['u'] = G("     ", "     ", "#   #", "#   #", "#   #", "#   #", " ####"),
        ['v'] = G("     ", "     ", "#   #", "#   #", "#   #", " # # ", "  #  "),
        ['w'] = G("     ", "     ", "#   #", "# # #", "# # #", "# # #", " # # "),
        ['x'] = G("     ", "     ", "#   #", " # # ", "  #  ", " # # ", "#   #"),
        ['y'] = G("     ", "     ", "#   #", "#   #", " ####", "    #", " ### "),
        ['z'] = G("     ", "     ", "#####", "   # ", "  #  ", " #   ", "#####"),
        ['0'] = G(" ### ", "#  ##", "# # #", "# # #", "##  #", "#   #", " ### "),
        ['1'] = G("  #  ", " ##  ", "  #  ", "  #  ", "  #  ", "  #  ", " ### "),
        ['2'] = G(" ### ", "#   #", "    #", "  ## ", " #   ", "#    ", "#####"),
        ['3'] = G("#### ", "    #", "    #", " ### ", "    #", "    #", "#### "),
        ['4'] = G("   # ", "  ## ", " # # ", "#  # ", "#####", "   # ", "   # "),
        ['5'] = G("#####", "#    ", "#### ", "    #", "    #", "#   #", " ### "),
        ['6'] = G("  ## ", " #   ", "#    ", "#### ", "#   #", "#   #", " ### "),
        ['7'] = G("#####", "    #", "   # ", "  #  ", "  #  ", "  #  ", "  #  "),
        ['8'] = G(" ### ", "#   #", "#   #", " ### ", "#   #", "#   #", " ### "),
        ['9'] = G(" ### ", "#   #", "#   #", " ####", "    #", "   # ", " ##  "),
        ['-'] = G("     ", "     ", "     ", "#####", "     ", "     ", "     "),
        ['\u2013'] = G("     ", "     ", "     ", "#####", "     ", "     ", "     "),
        ['\u2014'] = G("     ", "     ", "     ", "#####", "     ", "     ", "     "),
        ['_'] = G("     ", "     ", "     ", "     ", "     ", "     ", "#####"),
        ['.'] = G("     ", "     ", "     ", "     ", "     ", "     ", "  #  "),
        [','] = G("     ", "     ", "     ", "     ", "     ", "  #  ", " #   "),
        [':'] = G("     ", "  #  ", "     ", "     ", "     ", "  #  ", "     "),
        [';'] = G("     ", "  #  ", "     ", "     ", "     ", "  #  ", " #   "),
        ['/'] = G("    #", "    #", "   # ", "  #  ", " #   ", "#    ", "#    "),
        ['\\'] = G("#    ", "#    ", " #   ", "  #  ", "   # ", "    #", "    #"),
        ['('] = G("   # ", "  #  ", " #   ", " #   ", " #   ", "  #  ", "   # "),
        [')'] = G(" #   ", "  #  ", "   # ", "   # ", "   # ", "  #  ", " #   "),
        ['['] = G("  ###", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "  ###"),
        [']'] = G("###  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "###  "),
        ['+'] = G("     ", "  #  ", "  #  ", "#####", "  #  ", "  #  ", "     "),
        ['='] = G("     ", "     ", "#####", "     ", "#####", "     ", "     "),
        ['%'] = G("##   ", "##  #", "   # ", "  #  ", " #   ", "#  ##", "   ##"),
        ['\''] = G("  #  ", "  #  ", " #   ", "     ", "     ", "     ", "     "),
        ['\u2019'] = G("  #  ", "  #  ", " #   ", "     ", "     ", "     ", "     "),
        ['"'] = G(" # # ", " # # ", " # # ", "     ", "     ", "     ", "     "),
        ['!'] = G("  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "     ", "  #  "),
        ['?'] = G(" ### ", "#   #", "    #", "   # ", "  #  ", "     ", "  #  "),
        ['&'] = G(" ##  ", "#  # ", "#  # ", " #   ", "# # #", "#  # ", " ## #"),
        ['#'] = G(" # # ", " # # ", "#####", " # # ", "#####", " # # ", " # # "),
        ['*'] = G("     ", "# # #", " ### ", "#####", " ### ", "# # #", "     "),
        ['<'] = G("   # ", "  #  ", " #   ", "#    ", " #   ", "  #  ", "   # "),
        ['>'] = G(" #   ", "  #  ", "   # ", "    #", "   # ", "  #  ", " #   "),
        ['@'] = G(" ### ", "#   #", "# ###", "# # #", "# ###", "#    ", " ####"),
        ['~'] = G("     ", "     ", " ##  ", "#  # ", "  ## ", "     ", "     "),
        ['|'] = G("  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  "),
        ['\u00B7'] = G("     ", "     ", "     ", "  #  ", "     ", "     ", "     "),
        ['\u2022'] = G("     ", "     ", "     ", " ### ", " ### ", "     ", "     "),
        ['\u00D7'] = G("     ", "     ", "#   #", " # # ", "  #  ", " # # ", "#   #"),
        ['\u00B0'] = G(" ##  ", "#  # ", " ##  ", "     ", "     ", "     ", "     "),
    };
}
