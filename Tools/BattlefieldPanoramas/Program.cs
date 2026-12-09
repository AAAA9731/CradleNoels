using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using AicTmapToCmap;
using CradleLoader.Map.Authoring;
using CradleToolkit.Map.Assets;
using CradleToolkit.Map.Rendering;
using Newtonsoft.Json.Linq;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 3)
        {
            Console.Error.WriteLine("BattlefieldPanoramas <game directory> <MapAssetExtractor cache> <output directory>");
            return 2;
        }
        try
        {
            var exporter = new Exporter(args[0], args[1]);
            exporter.Export(args[2]);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.GetBaseException().Message);
            return 1;
        }
    }
}

internal sealed class Exporter
{
    private const int Cell = 28;
    private const string SummonPrefix = "Summon_";
    private readonly string mapDirectory;
    private readonly ChipCatalog chipTable;
    private readonly MapChipCatalog catalog;
    private readonly MapChipImages images;
    private readonly Dictionary<string, IReadOnlyList<MapDrawItem>> scenery = new(StringComparer.Ordinal);
    private readonly HashSet<string> missingTiles = new(StringComparer.Ordinal);

    public Exporter(string game, string cache)
    {
        mapDirectory = Path.Combine(game, "AliceInCradle_Data", "StreamingAssets", "m2d");
        string table = Path.Combine(mapDirectory, "__m2d_chips.dat");
        using var sha = SHA1.Create();
        using var stream = File.OpenRead(table);
        string hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        var extracted = JObject.Parse(File.ReadAllText(Path.Combine(cache, "catalog.json")));
        if (!string.Equals(hash, (string?)extracted["chipTableSha1"], StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The chip atlas does not match this game installation.");
        chipTable = ChipCatalog.Load(table);
        catalog = MapChipCatalog.Load(cache);
        images = new MapChipImages(catalog);
    }

    public void Export(string output)
    {
        Directory.CreateDirectory(output);
        var areas = new XElement("battlefields");
        int maps = 0, battleMaps = 0;
        // Use the same registry as M2DInitializeLoader so editor backups cannot replace live maps.
        foreach (string line in File.ReadLines(Path.Combine(mapDirectory, "__m2d_list.dat")))
        {
            string key = line.Trim();
            if (key.Length == 0 || key.StartsWith("//", StringComparison.Ordinal)) continue;
            string file = Path.Combine(mapDirectory, key + ".tmap");
            maps++;
            // Only label records can become arenas. Skip parsing scenery maps without the marker.
            if (!Encoding.ASCII.GetString(File.ReadAllBytes(file)).Contains(SummonPrefix)) continue;
            var doc = Read(file);
            var battles = MapDrawList.LabelPoints(doc)
                .Where(p => p.Key.StartsWith(SummonPrefix, StringComparison.Ordinal) && p.Key.Length > SummonPrefix.Length)
                .ToList();
            if (battles.Count == 0) continue;
            battleMaps++;
            var draw = MapDrawList.Build(doc, catalog, null);
            foreach (var area in battles)
            {
                var rect = area.Bounds;
                if (rect.Width <= 0 || rect.Height <= 0)
                    throw new InvalidDataException($"Empty battlefield: {doc.Key}/{area.Key}");
                string picture = $"{key}-{area.LayerIndex}-{area.ElementIndex}.png";
                Render(draw, doc.Key, rect, Path.Combine(output, picture));
                areas.Add(new XElement("area", new XAttribute("map", key),
                    new XAttribute("layer", doc.Layers[area.LayerIndex].Name), new XAttribute("label", area.Key),
                    new XAttribute("x", rect.X / Cell), new XAttribute("y", rect.Y / Cell),
                    new XAttribute("w", rect.Width / Cell), new XAttribute("h", rect.Height / Cell),
                    new XAttribute("image", picture)));
            }
        }
        if (!areas.HasElements) throw new InvalidDataException("No battlefield labels found.");
        new XDocument(areas).Save(Path.Combine(output, "catalog.xml"));
        Console.WriteLine($"{maps} maps scanned, {battleMaps} battle maps, {areas.Elements().Count()} panoramas. Unresolved tile types: {missingTiles.Count}.");
    }

    private CmapDocument Read(string file)
    {
        var diagnostics = new DiagnosticSink();
        var map = new TmapConverter(file, chipTable, diagnostics).Convert();
        if (diagnostics.HasErrors) throw new InvalidDataException($"Invalid map: {file}");
        return map;
    }

    private void Render(IReadOnlyList<MapDrawItem> items, string key, Rect crop, string output)
    {
        double scale = Math.Min(1, Math.Min(1120 / crop.Width, 640 / crop.Height));
        int width = Math.Max(1, (int)Math.Ceiling(crop.Width * scale));
        int height = Math.Max(1, (int)Math.Ceiling(crop.Height * scale));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, -crop.X * scale, -crop.Y * scale));
            dc.PushClip(new RectangleGeometry(crop));
            Draw(dc, items, crop, new HashSet<string>(StringComparer.Ordinal) { key }, scale, true);
            dc.Pop();
            dc.Pop();
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(output);
        encoder.Save(file);
    }

    private void Draw(DrawingContext dc, IReadOnlyList<MapDrawItem> items, Rect view, HashSet<string> parents, double scale, bool root)
    {
        var batch = new List<MapDrawItem>();
        void Flush()
        {
            if (batch.Count == 0) return;
            MapRenderer.Render(dc, batch, images, view, scale);
            batch.Clear();
        }
        foreach (var item in items)
        {
            if (item.Kind == MapDrawKind.SubMapMarker)
            {
                Flush();
                DrawSubMap(dc, item.Element!, view, parents, scale);
                continue;
            }
            if (!view.IntersectsWith(item.Bounds) || (!root && item.Kind == MapDrawKind.Background)) continue;
            if (item.Kind == MapDrawKind.MissingImage ||
                (item.Chip != null && (item.Extra != null ? images.GetExtra(item.Extra) : images.Get(item.Chip)) == null))
            {
                missingTiles.Add(item.Element?.Image ?? "");
                continue;
            }
            batch.Add(item);
        }
        Flush();
    }

    private void DrawSubMap(DrawingContext dc, CmapElement sub, Rect view, HashSet<string> parents, double scale)
    {
        if (sub.ScaleX == 0 || sub.ScaleY == 0 || !parents.Add(sub.TargetMap)) return;
        if (!scenery.TryGetValue(sub.TargetMap, out var draw))
        {
            var child = Read(Path.Combine(mapDirectory, sub.TargetMap + ".tmap"));
            scenery[sub.TargetMap] = draw = MapDrawList.Build(child, catalog, null);
        }
        var bounds = draw.First(i => i.Kind == MapDrawKind.Background).Bounds;
        double sx = sub.ScaleX, sy = sub.ScaleY;
        double stepX = bounds.Width * Math.Abs(sx) * sub.IntervalX;
        double stepY = bounds.Height * Math.Abs(sy) * sub.IntervalY;
        // Freeze the vanilla M2SubMap.fineCam parallax at the center of the battlefield.
        double baseX = (sub.BaseX + 0.5) * Cell, baseY = (sub.BaseY + 0.5) * Cell;
        double originX = baseX + (view.X + view.Width / 2 - baseX) * (1 - sub.ScrollX)
            - sx * (sub.X + 0.5) * Cell - (sub.RepeatX - 1) * stepX / 2;
        double originY = baseY + (view.Y + view.Height / 2 - baseY) * (1 - sub.ScrollY)
            - sy * (sub.Y + 0.5) * Cell - (sub.RepeatY - 1) * stepY / 2;
        for (int y = 0; y < sub.RepeatY; y++)
        for (int x = 0; x < sub.RepeatX; x++)
        {
            var matrix = new Matrix(sx, 0, 0, sy, originX + x * stepX, originY + y * stepY);
            var inverse = matrix;
            inverse.Invert();
            var visible = new MatrixTransform(inverse).TransformBounds(view);
            if (!bounds.IntersectsWith(visible)) continue;
            dc.PushTransform(new MatrixTransform(matrix));
            Draw(dc, draw, visible, parents, scale, false);
            dc.Pop();
        }
        parents.Remove(sub.TargetMap);
    }
}
