using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using SlideHawk.Models;

namespace SlideHawk.Services;

public static partial class Pptx
{
    private static readonly XNamespace A = NsA, P = NsP, R = NsR, Rel = NsRel;
    private static readonly XNamespace C = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private static readonly XNamespace P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private static readonly XNamespace Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Reads a PowerPoint file. Text, shapes, pictures, tables, charts (their data), notes, sections,
    /// transitions, hidden slides, backgrounds and the theme's colors and fonts come across; effects SlideHawk doesn't
    /// have are simplified.</summary>
    public static Presentation Load(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var pkg = new Package(zip);
        var presPath = pkg.Target("", "_rels/.rels", "officeDocument") ?? "ppt/presentation.xml";
        var pres = pkg.Xml(presPath) ?? throw new InvalidDataException("This file doesn't look like a PowerPoint presentation.");
        var presRels = pkg.Rels(presPath);

        var p = new Presentation { Title = Path.GetFileNameWithoutExtension(path), Slides = [] };
        var size = pres.Root?.Element(P + "sldSz");
        if (size != null)
        {
            p.Width = Math.Round(Long(size, "cx", 12192000) / Emu, 2);
            p.Height = Math.Round(Long(size, "cy", 6858000) / Emu, 2);
        }

        // Document properties
        if (pkg.Xml("docProps/core.xml")?.Root is XElement core)
        {
            XNamespace dc = "http://purl.org/dc/elements/1.1/";
            var title = core.Element(dc + "title")?.Value;
            if (!string.IsNullOrWhiteSpace(title)) p.Title = title;
            p.Author = core.Element(dc + "creator")?.Value ?? "";
        }

        // Slide order and sections
        var slideIds = pres.Root?.Element(P + "sldIdLst")?.Elements(P + "sldId").ToList() ?? [];
        var sectionStarts = new Dictionary<string, string>();
        var sectionList = pres.Descendants(P14 + "section").ToList();
        foreach (var sec in sectionList)
        {
            var first = sec.Descendants(P14 + "sldId").FirstOrDefault()?.Attribute("id")?.Value;
            if (first != null) sectionStarts[first] = sec.Attribute("name")?.Value ?? "Section";
        }

        Context? firstCtx = null;
        foreach (var sid in slideIds)
        {
            var rid = sid.Attribute(R + "id")?.Value;
            if (rid == null || !presRels.TryGetValue(rid, out var rel)) continue;
            var slidePath = rel.Target;
            try
            {
                var ctx = new Context(pkg, slidePath, p);
                firstCtx ??= ctx;
                var slide = ctx.ReadSlide();
                if (sectionStarts.TryGetValue(sid.Attribute("id")?.Value ?? "", out var name)) slide.SectionName = name;
                p.Slides.Add(slide);
            }
            catch
            {
                // A slide SlideHawk can't read becomes a blank slide rather than failing the whole file.
                p.Slides.Add(new Slide { Layout = SlideLayout.Blank, Notes = "SlideHawk couldn't read this slide." });
            }
        }
        if (firstCtx != null) p.Theme = firstCtx.Theme;
        if (p.Slides.Count == 0) p.Slides.Add(SlideFactory.Create(SlideLayout.Title, p));
        return p.Renumber();
    }

    private static long Long(XElement? e, string attr, long fallback = 0)
        => e?.Attribute(attr) is XAttribute a && long.TryParse(a.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private static double Dbl(XElement? e, string attr, double fallback = 0)
        => e?.Attribute(attr) is XAttribute a && double.TryParse(a.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    /// <summary>The parts of the zip, with relationship lookups.</summary>
    private sealed class Package(ZipArchive zip)
    {
        private readonly Dictionary<string, XDocument?> _xml = [];
        private readonly Dictionary<string, Dictionary<string, (string Type, string Target)>> _rels = [];

        public XDocument? Xml(string path)
        {
            path = path.TrimStart('/');
            if (_xml.TryGetValue(path, out var doc)) return doc;
            var e = zip.GetEntry(path);
            doc = null;
            if (e != null) try { using var s = e.Open(); doc = XDocument.Load(s); } catch { doc = null; }
            _xml[path] = doc;
            return doc;
        }

        public byte[]? Bytes(string path)
        {
            var e = zip.GetEntry(path.TrimStart('/'));
            if (e == null) return null;
            using var s = e.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }

        /// <summary>The relationships of a part: id → (type, absolute target path).</summary>
        public Dictionary<string, (string Type, string Target)> Rels(string partPath)
        {
            if (_rels.TryGetValue(partPath, out var r)) return r;
            r = [];
            string dir = Path.GetDirectoryName(partPath)?.Replace('\\', '/') ?? "";
            string relsPath = (dir.Length > 0 ? dir + "/" : "") + "_rels/" + Path.GetFileName(partPath) + ".rels";
            var doc = Xml(relsPath);
            if (doc?.Root != null)
                foreach (var rel in doc.Root.Elements(Rel + "Relationship"))
                {
                    var id = rel.Attribute("Id")?.Value;
                    var target = rel.Attribute("Target")?.Value;
                    if (id == null || target == null || rel.Attribute("TargetMode")?.Value == "External") continue;
                    r[id] = (rel.Attribute("Type")?.Value ?? "", Resolve(dir, target));
                }
            _rels[partPath] = r;
            return r;
        }

        public string? Target(string dir, string relsPath, string typeSuffix)
        {
            var doc = Xml(relsPath);
            var rel = doc?.Root?.Elements(Rel + "Relationship").FirstOrDefault(x => (x.Attribute("Type")?.Value ?? "").EndsWith("/" + typeSuffix));
            return rel == null ? null : Resolve(dir, rel.Attribute("Target")!.Value);
        }

        public string? RelOfType(string partPath, string typeSuffix)
            => Rels(partPath).Values.Where(v => v.Type.EndsWith("/" + typeSuffix)).Select(v => v.Target).FirstOrDefault();

        private static string Resolve(string dir, string target)
        {
            if (target.StartsWith('/')) return target.TrimStart('/');
            var parts = (dir.Length > 0 ? dir + "/" + target : target).Split('/').ToList();
            var stack = new List<string>();
            foreach (var part in parts)
            {
                if (part == "..") { if (stack.Count > 0) stack.RemoveAt(stack.Count - 1); }
                else if (part != "." && part.Length > 0) stack.Add(part);
            }
            return string.Join("/", stack);
        }
    }

    /// <summary>One slide with its layout, master and theme, for resolving inherited placeholders and colors.</summary>
    private sealed class Context
    {
        private readonly Package _pkg;
        private readonly string _slidePath;
        private readonly Presentation _p;
        private readonly XDocument _slide;
        private readonly string? _layoutPath, _masterPath;
        private readonly XDocument? _layout, _master;
        private readonly Dictionary<string, string> _scheme = [];
        private readonly Dictionary<string, string> _clrMap = new() { ["bg1"] = "lt1", ["tx1"] = "dk1", ["bg2"] = "lt2", ["tx2"] = "dk2" };
        private string _majorFont = "Calibri Light", _minorFont = "Calibri";
        public DeckTheme Theme { get; }

        public Context(Package pkg, string slidePath, Presentation p)
        {
            _pkg = pkg;
            _slidePath = slidePath;
            _p = p;
            _slide = pkg.Xml(slidePath) ?? throw new InvalidDataException("Missing slide");
            _layoutPath = pkg.RelOfType(slidePath, "slideLayout");
            _layout = _layoutPath == null ? null : pkg.Xml(_layoutPath);
            _masterPath = _layoutPath == null ? null : pkg.RelOfType(_layoutPath, "slideMaster");
            _master = _masterPath == null ? null : pkg.Xml(_masterPath);
            var themePath = _masterPath == null ? null : pkg.RelOfType(_masterPath, "theme");
            var theme = themePath == null ? null : pkg.Xml(themePath);
            if (theme != null)
            {
                var scheme = theme.Descendants(A + "clrScheme").FirstOrDefault();
                if (scheme != null)
                    foreach (var c in scheme.Elements())
                    {
                        var v = c.Element(A + "srgbClr")?.Attribute("val")?.Value ?? c.Element(A + "sysClr")?.Attribute("lastClr")?.Value;
                        if (v != null) _scheme[c.Name.LocalName] = "#" + v;
                    }
                _majorFont = theme.Descendants(A + "majorFont").FirstOrDefault()?.Element(A + "latin")?.Attribute("typeface")?.Value ?? _majorFont;
                _minorFont = theme.Descendants(A + "minorFont").FirstOrDefault()?.Element(A + "latin")?.Attribute("typeface")?.Value ?? _minorFont;
            }
            var map = _master?.Root?.Element(P + "clrMap");
            if (map != null) foreach (var a in map.Attributes()) _clrMap[a.Name.LocalName] = a.Value;

            // The theme SlideHawk uses for this presentation
            string bg = MasterBackgroundColor() ?? Scheme("bg1") ?? "#FFFFFF";
            Theme = new DeckTheme
            {
                Name = theme?.Root?.Attribute("name")?.Value is { Length: > 0 } n ? n : "Imported",
                Background = bg,
                Background2 = bg,
                Text = Scheme("tx1") ?? "#000000",
                Muted = Scheme("tx2") ?? "#595959",
                Surface = Scheme("bg2") ?? "#E7E6E6",
                Accent = Scheme("accent1") ?? "#4472C4",
                Accent2 = Scheme("accent2") ?? "#ED7D31",
                TitleFont = _majorFont,
                BodyFont = _minorFont,
                Decor = ThemeDecor.None,
            };
        }

        private string? Scheme(string name)
        {
            if (_clrMap.TryGetValue(name, out var mapped)) name = mapped;
            return _scheme.TryGetValue(name, out var v) ? v : null;
        }

        // ----- Colors -----

        /// <summary>A color from a fill element (srgbClr, schemeClr, sysClr, prstClr with lumMod/lumOff/tint/shade).</summary>
        private string? Color(XElement? fill)
        {
            if (fill == null) return null;
            var c = fill.Elements().FirstOrDefault(e => e.Name.LocalName is "srgbClr" or "schemeClr" or "sysClr" or "prstClr" or "scrgbClr");
            if (c == null) return null;
            string? hex = c.Name.LocalName switch
            {
                "srgbClr" => "#" + c.Attribute("val")?.Value,
                "schemeClr" => c.Attribute("val")?.Value == "phClr" ? Theme.Accent : Scheme(c.Attribute("val")?.Value ?? ""),
                "sysClr" => "#" + (c.Attribute("lastClr")?.Value ?? "000000"),
                "prstClr" => c.Attribute("val")?.Value switch { "white" => "#FFFFFF", "red" => "#FF0000", "blue" => "#0000FF", "green" => "#008000", "yellow" => "#FFFF00", "gray" => "#808080", _ => "#000000" },
                _ => null,
            };
            if (hex == null || hex.Length < 7) return null;
            var col = ColorTokens.Parse(hex);
            double r = col.R / 255.0, g = col.G / 255.0, b = col.B / 255.0;
            foreach (var mod in c.Elements())
            {
                double v = Dbl(mod, "val") / 100000;
                switch (mod.Name.LocalName)
                {
                    case "lumMod": (r, g, b) = Hsl(r, g, b, (h, s, l) => (h, s, l * v)); break;
                    case "lumOff": (r, g, b) = Hsl(r, g, b, (h, s, l) => (h, s, Math.Min(1, l + v))); break;
                    case "tint": r += (1 - r) * (1 - v); g += (1 - g) * (1 - v); b += (1 - b) * (1 - v); break;
                    case "shade": r *= v; g *= v; b *= v; break;
                }
            }
            return ColorTokens.Hex(System.Windows.Media.Color.FromRgb(To255(r), To255(g), To255(b)));
        }

        private static double Alpha(XElement? fill)
        {
            var c = fill?.Elements().FirstOrDefault();
            var a = c?.Element(A + "alpha");
            return a == null ? 1 : Math.Clamp(Dbl(a, "val", 100000) / 100000, 0, 1);
        }

        private static byte To255(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);

        private static (double, double, double) Hsl(double r, double g, double b, Func<double, double, double, (double, double, double)> f)
        {
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double h = 0, s = 0, l = (max + min) / 2;
            if (max != min)
            {
                double d = max - min;
                s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
                h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
                h /= 6;
            }
            (h, s, l) = f(h, s, l);
            if (s == 0) return (l, l, l);
            double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
            double Hue(double t) { if (t < 0) t += 1; if (t > 1) t -= 1; return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p; }
            return (Hue(h + 1.0 / 3), Hue(h), Hue(h - 1.0 / 3));
        }

        private string? MasterBackgroundColor()
        {
            foreach (var doc in new[] { _master })
            {
                var bgPr = doc?.Root?.Element(P + "cSld")?.Element(P + "bg");
                if (bgPr == null) continue;
                var solid = bgPr.Descendants(A + "solidFill").FirstOrDefault();
                if (solid != null) return Color(solid);
                var refEl = bgPr.Element(P + "bgRef");
                if (refEl != null) return Color(refEl);
            }
            return null;
        }

        // ----- Slide -----

        public Slide ReadSlide()
        {
            var root = _slide.Root!;
            var slide = new Slide { Elements = [], Transition = TransitionKind.None, Hidden = root.Attribute("show")?.Value == "0" };
            slide.Layout = LayoutKind();

            // Pictures and shapes from the master and layout that show on every slide (logos, bars…)
            if (root.Attribute("showMasterSp")?.Value != "0")
            {
                if (_layout?.Root?.Attribute("showMasterSp")?.Value != "0" && _master != null && _masterPath != null)
                    ReadTree(_master.Root?.Element(P + "cSld")?.Element(P + "spTree"), _masterPath, slide, inherited: true);
                if (_layout != null && _layoutPath != null)
                    ReadTree(_layout.Root?.Element(P + "cSld")?.Element(P + "spTree"), _layoutPath, slide, inherited: true);
            }
            ReadTree(root.Element(P + "cSld")?.Element(P + "spTree"), _slidePath, slide, inherited: false);
            slide.Background = Background();
            slide.Notes = Notes();
            ReadTransition(root, slide);
            AssignRoles(slide);
            return slide;
        }

        private SlideLayout LayoutKind() => _layout?.Root?.Attribute("type")?.Value switch
        {
            "title" => SlideLayout.Title,
            "secHead" => SlideLayout.Section,
            "twoObj" or "twoTxTwoObj" => SlideLayout.TwoColumn,
            "twoTxTwoObj2" or "objTx" => SlideLayout.Comparison,
            "titleOnly" => SlideLayout.TitleOnly,
            "blank" => SlideLayout.Blank,
            "picTx" => SlideLayout.Picture,
            "chart" or "chartAndTx" => SlideLayout.Chart,
            _ => SlideLayout.Content,
        };

        private static void AssignRoles(Slide slide)
        {
            int bodies = 0;
            foreach (var e in slide.Elements)
            {
                if (e.Role != "body") continue;
                if (++bodies == 2) e.Role = "body2";
                else if (bodies > 2) e.Role = "";
            }
            if (slide.Elements.Count(e => e.Role == "title") > 1)
                foreach (var e in slide.Elements.Where(e => e.Role == "title").Skip(1)) e.Role = "";
        }

        private record struct Frame(double OffX, double OffY, double ScaleX, double ScaleY, double ChX, double ChY)
        {
            public static readonly Frame Identity = new(0, 0, 1, 1, 0, 0);
            public double MapX(double x) => OffX + (x - ChX) * ScaleX;
            public double MapY(double y) => OffY + (y - ChY) * ScaleY;
        }

        private void ReadTree(XElement? tree, string partPath, Slide slide, bool inherited, Frame? frame = null)
        {
            if (tree == null) return;
            var f = frame ?? Frame.Identity;
            foreach (var node in tree.Elements())
            {
                var el = node;
                // Choose the fallback of compatibility blocks
                if (el.Name == Mc + "AlternateContent")
                    el = el.Element(Mc + "Fallback")?.Elements().FirstOrDefault() ?? el.Element(Mc + "Choice")?.Elements().FirstOrDefault() ?? el;
                try
                {
                    switch (el.Name.LocalName)
                    {
                        case "sp": ReadShape(el, partPath, slide, inherited, f); break;
                        case "pic": ReadPicture(el, partPath, slide, inherited, f); break;
                        case "graphicFrame": ReadGraphicFrame(el, partPath, slide, inherited, f); break;
                        case "cxnSp": ReadShape(el, partPath, slide, inherited, f, connector: true); break;
                        case "grpSp":
                            var x = el.Element(P + "grpSpPr")?.Element(A + "xfrm");
                            if (x == null) { ReadTree(el, partPath, slide, inherited, f); break; }
                            double offX = Long(x.Element(A + "off"), "x") / Emu, offY = Long(x.Element(A + "off"), "y") / Emu;
                            double extX = Long(x.Element(A + "ext"), "cx") / Emu, extY = Long(x.Element(A + "ext"), "cy") / Emu;
                            double chX = Long(x.Element(A + "chOff"), "x") / Emu, chY = Long(x.Element(A + "chOff"), "y") / Emu;
                            double chW = Long(x.Element(A + "chExt"), "cx") / Emu, chH = Long(x.Element(A + "chExt"), "cy") / Emu;
                            var inner = new Frame(f.MapX(offX), f.MapY(offY), f.ScaleX * (chW > 0 ? extX / chW : 1), f.ScaleY * (chH > 0 ? extY / chH : 1), chX, chY);
                            ReadTree(el, partPath, slide, inherited, inner);
                            break;
                    }
                }
                catch { /* skip anything unreadable */ }
            }
        }

        /// <summary>Position from an xfrm, mapped through any groups.</summary>
        private static bool ReadXfrm(XElement? xfrm, SlideElement e, Frame f)
        {
            if (xfrm == null) return false;
            var off = xfrm.Element(A + "off");
            var ext = xfrm.Element(A + "ext");
            if (off == null || ext == null) return false;
            double x = Long(off, "x") / Emu, y = Long(off, "y") / Emu, w = Long(ext, "cx") / Emu, h = Long(ext, "cy") / Emu;
            e.X = Math.Round(f.MapX(x), 1);
            e.Y = Math.Round(f.MapY(y), 1);
            e.W = Math.Round(w * f.ScaleX, 1);
            e.H = Math.Round(h * f.ScaleY, 1);
            e.Rotation = Math.Round(Dbl(xfrm, "rot") / 60000, 1);
            e.FlipH = xfrm.Attribute("flipH")?.Value == "1";
            e.FlipV = xfrm.Attribute("flipV")?.Value == "1";
            return true;
        }

        /// <summary>The placeholder in the layout (then the master) that a slide placeholder inherits from.</summary>
        private (XElement? Layout, XElement? Master) Inherited(XElement? ph)
        {
            if (ph == null) return (null, null);
            string type = ph.Attribute("type")?.Value ?? "body";
            string? idx = ph.Attribute("idx")?.Value;
            XElement? Find(XDocument? doc, bool byIdx)
            {
                var all = doc?.Descendants(P + "ph").ToList() ?? [];
                XElement? hit = null;
                if (byIdx && idx != null) hit = all.FirstOrDefault(x => x.Attribute("idx")?.Value == idx);
                hit ??= all.FirstOrDefault(x => (x.Attribute("type")?.Value ?? "body") == type || (type == "ctrTitle" && x.Attribute("type")?.Value == "title") || (type == "subTitle" && (x.Attribute("type")?.Value ?? "body") == "body"));
                return hit?.Ancestors().FirstOrDefault(a => a.Name.LocalName is "sp" or "pic" or "graphicFrame");
            }
            return (Find(_layout, true), Find(_master, false));
        }

        private static bool IsPlaceholderPart(string partPath) => partPath.Contains("slideLayout") || partPath.Contains("slideMaster");

        private void ReadShape(XElement sp, string partPath, Slide slide, bool inherited, Frame f, bool connector = false)
        {
            var ph = sp.Descendants(P + "ph").FirstOrDefault();
            // On the master and layouts, placeholders are templates: they show on the slide only through the slide's own placeholders.
            if (inherited && ph != null) return;
            var spPr = sp.Element(P + "spPr");
            var (layoutSp, masterSp) = Inherited(ph);
            string geom = spPr?.Element(A + "prstGeom")?.Attribute("prst")?.Value ?? (spPr?.Element(A + "custGeom") != null ? "rect" : layoutSp?.Element(P + "spPr")?.Element(A + "prstGeom")?.Attribute("prst")?.Value ?? "rect");
            var txBody = sp.Element(P + "txBody");
            bool hasText = txBody?.Descendants(A + "t").Any(t => t.Value.Length > 0) == true;

            var fillEl = spPr?.Element(A + "solidFill") ?? spPr?.Element(A + "gradFill")?.Descendants(A + "gs").FirstOrDefault();
            bool noFill = spPr?.Element(A + "noFill") != null;
            string? fill = noFill ? null : Color(fillEl);
            if (fill == null && !noFill && sp.Element(P + "style")?.Element(A + "fillRef") is XElement fr && Long(fr, "idx") > 0 && ph == null && !connector) fill = Color(fr);
            var ln = spPr?.Element(A + "ln");
            string? line = ln?.Element(A + "noFill") != null ? null : Color(ln?.Element(A + "solidFill"));
            if (line == null && ln?.Element(A + "noFill") == null && sp.Element(P + "style")?.Element(A + "lnRef") is XElement lr && Long(lr, "idx") > 0 && ph == null) line = Color(lr);
            double lineWidth = ln?.Attribute("w") != null ? Math.Max(0.5, Long(ln, "w") / Emu) : 1.33;

            bool isLine = connector || geom is "line" or "straightConnector1" or "bentConnector3" or "curvedConnector3";
            TextFrame tf;
            if (isLine)
            {
                var s = new ShapeElement { Shape = ln?.Element(A + "tailEnd") is XElement te && te.Attribute("type")?.Value is string tt && tt != "none" ? ShapeKind.Arrow : ShapeKind.Line, Fill = null, Line = line ?? Theme.Text, LineWidth = lineWidth, Paragraphs = [] };
                tf = s;
            }
            else if (geom == "rect" && fill == null && line == null || ph != null && fill == null && line == null && geom == "rect")
                tf = new TextFrame { Fill = null, Line = null };
            else
            {
                var kind = ShapeFromPreset(geom);
                var s = new ShapeElement { Shape = kind, Fill = fill, Line = line, LineWidth = line == null ? 0 : lineWidth, Paragraphs = [] };
                if (kind == ShapeKind.RoundRect)
                {
                    var adj = spPr?.Element(A + "prstGeom")?.Descendants(A + "gd").FirstOrDefault();
                    s.Adjust = adj == null ? 0.1667 : Math.Clamp(ParseFormula(adj.Attribute("fmla")?.Value) / 100000, 0, 0.5);
                }
                tf = s;
            }
            tf.Opacity = fill != null ? Alpha(fillEl) : 1;
            if (tf is ShapeElement && tf.Opacity < 1 && fill != null) { /* shape fill transparency applies to the whole shape here */ }
            tf.Name = sp.Descendants(P + "cNvPr").FirstOrDefault()?.Attribute("name")?.Value ?? "";
            tf.AltText = sp.Descendants(P + "cNvPr").FirstOrDefault()?.Attribute("descr")?.Value ?? "";
            if (!ReadXfrm(spPr?.Element(A + "xfrm"), tf, f) && !ReadXfrm(layoutSp?.Element(P + "spPr")?.Element(A + "xfrm"), tf, Frame.Identity) && !ReadXfrm(masterSp?.Element(P + "spPr")?.Element(A + "xfrm"), tf, Frame.Identity))
                return; // nowhere to put it
            if (tf is ShapeElement { IsLine: true } lineShape)
            {
                lineShape.LineUp = tf.FlipV;
                tf.FlipV = false;
            }

            string phType = ph?.Attribute("type")?.Value ?? (ph != null ? "body" : "");
            tf.Role = phType switch
            {
                "title" or "ctrTitle" => "title",
                "subTitle" => "subtitle",
                "body" or "obj" when ph != null => "body",
                _ => "",
            };
            if (ph != null && !hasText && phType is "dt" or "ftr" or "sldNum") return;
            if (ph != null && !hasText && tf.Role == "") return;
            if (inherited) { tf.Locked = true; tf.Role = "deco"; if (string.IsNullOrEmpty(tf.Name)) tf.Name = "From the slide master"; }

            if (txBody != null && !isLine) ReadText(txBody, tf, phType, layoutSp, masterSp);
            if (tf is TextFrame { } plain && plain is not ShapeElement && !plain.HasText && plain.Role == "" && !inherited) return;
            slide.Elements.Add(tf);
        }

        private static double ParseFormula(string? fmla)
        {
            if (fmla == null) return 16667;
            var parts = fmla.Split(' ');
            return parts.Length == 2 && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 16667;
        }

        private static ShapeKind ShapeFromPreset(string prst) => prst switch
        {
            "roundRect" or "round2SameRect" or "snipRoundRect" or "flowChartAlternateProcess" => ShapeKind.RoundRect,
            "ellipse" or "flowChartConnector" => ShapeKind.Ellipse,
            "triangle" or "flowChartExtract" => ShapeKind.Triangle,
            "rtTriangle" => ShapeKind.RightTriangle,
            "diamond" or "flowChartDecision" => ShapeKind.Diamond,
            "parallelogram" or "flowChartInputOutput" => ShapeKind.Parallelogram,
            "trapezoid" => ShapeKind.Trapezoid,
            "pentagon" or "homePlate" => ShapeKind.Pentagon,
            "hexagon" => ShapeKind.Hexagon,
            "octagon" => ShapeKind.Octagon,
            "star5" or "star4" or "star6" or "star7" => ShapeKind.Star5,
            "star8" or "star10" or "star12" or "star16" or "star24" or "star32" => ShapeKind.Star8,
            "heart" => ShapeKind.Heart,
            "plus" or "mathPlus" => ShapeKind.Plus,
            "rightArrow" or "notchedRightArrow" or "stripedRightArrow" => ShapeKind.ArrowRight,
            "leftArrow" => ShapeKind.ArrowLeft,
            "upArrow" => ShapeKind.ArrowUp,
            "downArrow" => ShapeKind.ArrowDown,
            "leftRightArrow" => ShapeKind.ArrowLeftRight,
            "chevron" => ShapeKind.Chevron,
            "wedgeRectCallout" or "wedgeRoundRectCallout" or "wedgeEllipseCallout" or "cloudCallout" => ShapeKind.Callout,
            "cloud" => ShapeKind.Cloud,
            _ => ShapeKind.Rectangle,
        };

        /// <summary>Default run size (in hundredths of a point) for a placeholder type and level from the master's text styles.</summary>
        private double DefaultSize(string phType, int level, XElement? layoutSp, XElement? masterSp, XElement? localLst)
        {
            string lvl = $"lvl{level + 1}pPr";
            foreach (var lst in new[] { localLst, layoutSp?.Element(P + "txBody")?.Element(A + "lstStyle"), masterSp?.Element(P + "txBody")?.Element(A + "lstStyle") })
            {
                var sz = lst?.Element(A + lvl)?.Element(A + "defRPr")?.Attribute("sz")?.Value;
                if (sz != null && double.TryParse(sz, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return v;
            }
            var styles = _master?.Root?.Element(P + "txStyles");
            var style = phType switch
            {
                "title" or "ctrTitle" => styles?.Element(P + "titleStyle"),
                "" => styles?.Element(P + "otherStyle"),
                _ => styles?.Element(P + "bodyStyle"),
            };
            var s2 = style?.Element(A + lvl)?.Element(A + "defRPr")?.Attribute("sz")?.Value;
            if (s2 != null && double.TryParse(s2, NumberStyles.Float, CultureInfo.InvariantCulture, out var v2)) return v2;
            return phType switch { "title" or "ctrTitle" => 4400, "" => 1800, _ => level == 0 ? 2800 : 2400 };
        }

        /// <summary>Whether a placeholder's paragraphs are bulleted by default (body text on most masters).</summary>
        private bool DefaultBullet(string phType, int level)
        {
            if (phType is not ("body" or "obj")) return false;
            var style = _master?.Root?.Element(P + "txStyles")?.Element(P + "bodyStyle")?.Element(A + $"lvl{level + 1}pPr");
            if (style == null) return true;
            return style.Element(A + "buNone") == null && (style.Element(A + "buChar") != null || style.Element(A + "buAutoNum") != null);
        }

        private void ReadText(XElement txBody, TextFrame tf, string phType, XElement? layoutSp, XElement? masterSp)
        {
            var bodyPr = txBody.Element(A + "bodyPr");
            var inheritedBody = layoutSp?.Element(P + "txBody")?.Element(A + "bodyPr") ?? masterSp?.Element(P + "txBody")?.Element(A + "bodyPr");
            string? anchor = bodyPr?.Attribute("anchor")?.Value ?? inheritedBody?.Attribute("anchor")?.Value;
            tf.Anchor = anchor switch { "ctr" => TextAnchor.Middle, "b" => TextAnchor.Bottom, _ => tf is ShapeElement && anchor == null ? TextAnchor.Middle : TextAnchor.Top };
            if (phType is "title" or "ctrTitle" && anchor == null) tf.Anchor = phType == "ctrTitle" ? TextAnchor.Bottom : TextAnchor.Middle;
            tf.Padding = Math.Round(bodyPr?.Attribute("lIns") != null ? Long(bodyPr, "lIns") / Emu : 9.6, 1);
            tf.AutoFit = (bodyPr?.Element(A + "normAutofit") ?? inheritedBody?.Element(A + "normAutofit")) != null || phType is "title" or "ctrTitle" or "body" or "obj";
            double fontScale = Dbl(bodyPr?.Element(A + "normAutofit"), "fontScale", 100000) / 100000;
            var localLst = txBody.Element(A + "lstStyle");

            tf.Font = phType is "title" or "ctrTitle" ? "title" : "body";
            tf.Color = phType == "" && tf is ShapeElement { Fill: not null } ? "#FFFFFF" : "text";
            tf.Bold = false;
            var paragraphs = new List<TextPara>();
            double baseSize = DefaultSize(phType, 0, layoutSp, masterSp, localLst) / 100 / 0.75 * fontScale;
            tf.FontSize = Math.Round(baseSize, 2);
            foreach (var pEl in txBody.Elements(A + "p"))
            {
                var pPr = pEl.Element(A + "pPr");
                int level = (int)Long(pPr, "lvl");
                var para = new TextPara
                {
                    Level = Math.Min(4, level),
                    Align = (pPr?.Attribute("algn")?.Value ?? Inherit(layoutSp, masterSp, level, "algn")) switch { "ctr" => TextAlign.Center, "r" => TextAlign.Right, "just" or "dist" => TextAlign.Justify, _ => TextAlign.Left },
                    SpaceAfter = 0.2,
                };
                if (pPr?.Element(A + "buNone") != null) para.Bullet = BulletKind.None;
                else if (pPr?.Element(A + "buAutoNum") != null) para.Bullet = BulletKind.Number;
                else if (pPr?.Element(A + "buChar") != null) para.Bullet = BulletKind.Bullet;
                else para.Bullet = DefaultBullet(phType, level) ? BulletKind.Bullet : BulletKind.None;
                if (para.Bullet != BulletKind.None) para.SpaceAfter = 0.3;
                var lnSpc = pPr?.Element(A + "lnSpc")?.Element(A + "spcPct");
                if (lnSpc != null) para.LineSpacing = Math.Round(Dbl(lnSpc, "val", 100000) / 100000 * 1.2, 2);
                double levelSize = DefaultSize(phType, level, layoutSp, masterSp, localLst) / 100 / 0.75 * fontScale;
                foreach (var node in pEl.Elements())
                {
                    if (node.Name == A + "br") { paragraphs.Add(para); para = new TextPara { Level = para.Level, Align = para.Align, Bullet = BulletKind.None, SpaceAfter = para.SpaceAfter }; continue; }
                    if (node.Name != A + "r" && node.Name != A + "fld") continue;
                    var text = node.Element(A + "t")?.Value ?? "";
                    if (text.Length == 0) continue;
                    var rPr = node.Element(A + "rPr");
                    var run = new TextRun { Text = text };
                    double px = rPr?.Attribute("sz") != null ? Dbl(rPr, "sz") / 100 / 0.75 * fontScale : levelSize;
                    if (Math.Abs(px - tf.FontSize) > 0.3) run.Size = Math.Round(px, 2);
                    run.Bold = rPr?.Attribute("b")?.Value is "1" or "true" || rPr?.Attribute("b") == null && phType is "title" or "ctrTitle" && InheritBold(masterSp);
                    run.Italic = rPr?.Attribute("i")?.Value is "1" or "true";
                    run.Underline = rPr?.Attribute("u") is XAttribute u && u.Value != "none";
                    run.Strike = rPr?.Attribute("strike") is XAttribute st && st.Value != "noStrike";
                    var color = Color(rPr?.Element(A + "solidFill"));
                    if (color != null && !color.Equals(Theme.Text, StringComparison.OrdinalIgnoreCase)) run.Color = color;
                    var face = rPr?.Element(A + "latin")?.Attribute("typeface")?.Value;
                    if (face != null) run.Font = face switch { "+mj-lt" => "title", "+mn-lt" => "body", _ => face == (phType is "title" or "ctrTitle" ? _majorFont : _minorFont) ? null : face };
                    para.Runs.Add(run);
                }
                paragraphs.Add(para);
            }
            // drop trailing empty paragraphs PowerPoint keeps
            while (paragraphs.Count > 1 && paragraphs[^1].Runs.Count == 0) paragraphs.RemoveAt(paragraphs.Count - 1);
            tf.Paragraphs = paragraphs.Any(p => p.Runs.Count > 0) ? paragraphs : [];
        }

        private string? Inherit(XElement? layoutSp, XElement? masterSp, int level, string attr)
        {
            foreach (var sp in new[] { layoutSp, masterSp })
            {
                var v = sp?.Element(P + "txBody")?.Element(A + "lstStyle")?.Element(A + $"lvl{level + 1}pPr")?.Attribute(attr)?.Value;
                if (v != null) return v;
            }
            return null;
        }

        private bool InheritBold(XElement? masterSp)
        {
            var b = _master?.Root?.Element(P + "txStyles")?.Element(P + "titleStyle")?.Element(A + "lvl1pPr")?.Element(A + "defRPr")?.Attribute("b")?.Value;
            return b is "1" or "true";
        }

        private void ReadPicture(XElement pic, string partPath, Slide slide, bool inherited, Frame f)
        {
            var ph = pic.Descendants(P + "ph").FirstOrDefault();
            if (inherited && ph != null) return;
            var blip = pic.Descendants(A + "blip").FirstOrDefault();
            var rid = blip?.Attribute(R + "embed")?.Value;
            if (rid == null || !_pkg.Rels(partPath).TryGetValue(rid, out var rel)) return;
            var data = _pkg.Bytes(rel.Target);
            if (data == null) return;
            var ext = Path.GetExtension(rel.Target);
            if (ext.ToLowerInvariant() is ".emf" or ".wmf" or ".svg") return; // not something WPF can draw
            var e = new PictureElement { MediaId = _p.AddMedia(data, ext), Fit = PictureFit.Stretch };
            var spPr = pic.Element(P + "spPr");
            var (layoutSp, masterSp) = Inherited(ph);
            if (!ReadXfrm(spPr?.Element(A + "xfrm"), e, f) && !ReadXfrm(layoutSp?.Element(P + "spPr")?.Element(A + "xfrm"), e, Frame.Identity) && !ReadXfrm(masterSp?.Element(P + "spPr")?.Element(A + "xfrm"), e, Frame.Identity)) return;
            if (pic.Descendants(A + "srcRect").FirstOrDefault()?.Attributes().Any() == true) e.Fit = PictureFit.Crop;
            var geom = spPr?.Element(A + "prstGeom")?.Attribute("prst")?.Value;
            if (geom == "roundRect") e.CornerRadius = Math.Round(Math.Min(e.W, e.H) * 0.1667, 1);
            if (geom == "ellipse") e.CornerRadius = Math.Round(Math.Min(e.W, e.H) / 2, 1);
            var ln = spPr?.Element(A + "ln");
            if (ln != null && ln.Element(A + "noFill") == null && Color(ln.Element(A + "solidFill")) is string lc) { e.Line = lc; e.LineWidth = Math.Max(0.5, Long(ln, "w", 9525) / Emu); }
            e.Name = pic.Descendants(P + "cNvPr").FirstOrDefault()?.Attribute("name")?.Value ?? "Picture";
            e.AltText = pic.Descendants(P + "cNvPr").FirstOrDefault()?.Attribute("descr")?.Value ?? "";
            if (ph != null) e.Role = "picture";
            if (inherited) { e.Locked = true; e.Role = "deco"; }
            slide.Elements.Add(e);
        }

        private void ReadGraphicFrame(XElement gf, string partPath, Slide slide, bool inherited, Frame f)
        {
            if (inherited) return;
            var xfrm = gf.Element(P + "xfrm");
            var data = gf.Descendants(A + "graphicData").FirstOrDefault();
            if (data == null) return;
            var tbl = data.Element(A + "tbl");
            if (tbl != null)
            {
                var t = new TableElement { Cells = [] };
                if (!ReadXfrm(xfrm, t, f)) return;
                foreach (var tr in tbl.Elements(A + "tr"))
                    t.Cells.Add(tr.Elements(A + "tc").Select(tc => string.Join("\n", tc.Descendants(A + "p").Select(p => string.Concat(p.Descendants(A + "t").Select(x => x.Value))))).ToList());
                var tblPr = tbl.Element(A + "tblPr");
                t.HeaderRow = tblPr?.Attribute("firstRow")?.Value == "1";
                t.FirstColumn = tblPr?.Attribute("firstCol")?.Value == "1";
                t.Banded = tblPr?.Attribute("bandRow")?.Value == "1";
                var sz = tbl.Descendants(A + "rPr").Select(r => r.Attribute("sz")?.Value).FirstOrDefault(s => s != null);
                t.FontSize = sz != null && double.TryParse(sz, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? Math.Round(v / 100 / 0.75, 2) : 24;
                t.Name = gf.Descendants(P + "cNvPr").FirstOrDefault()?.Attribute("name")?.Value ?? "Table";
                if (t.Rows > 0) slide.Elements.Add(t);
                return;
            }
            var chartRef = data.Element(C + "chart");
            var rid = chartRef?.Attribute(R + "id")?.Value;
            if (rid != null && _pkg.Rels(partPath).TryGetValue(rid, out var rel) && _pkg.Xml(rel.Target) is XDocument chartDoc)
            {
                var ch = ReadChart(chartDoc);
                if (ch == null) return;
                if (!ReadXfrm(xfrm, ch, f)) return;
                ch.Name = gf.Descendants(P + "cNvPr").FirstOrDefault()?.Attribute("name")?.Value ?? "Chart";
                ch.FontSize = Math.Max(14, Math.Min(28, ch.H / 18));
                slide.Elements.Add(ch);
            }
        }

        private static ChartElement? ReadChart(XDocument doc)
        {
            var plot = doc.Descendants(C + "plotArea").FirstOrDefault();
            var group = plot?.Elements().FirstOrDefault(e => e.Name.LocalName is "barChart" or "bar3DChart" or "lineChart" or "line3DChart" or "areaChart" or "area3DChart" or "pieChart" or "pie3DChart" or "doughnutChart");
            if (group == null) return null;
            var ch = new ChartElement
            {
                Chart = group.Name.LocalName switch
                {
                    "barChart" or "bar3DChart" => group.Element(C + "barDir")?.Attribute("val")?.Value == "bar" ? ChartKind.Bar : ChartKind.Column,
                    "lineChart" or "line3DChart" => ChartKind.Line,
                    "areaChart" or "area3DChart" => ChartKind.Area,
                    "doughnutChart" => ChartKind.Doughnut,
                    _ => ChartKind.Pie,
                },
                Series = [],
                HighlightMax = false,
            };
            foreach (var ser in group.Elements(C + "ser"))
            {
                var name = ser.Element(C + "tx")?.Descendants(C + "v").FirstOrDefault()?.Value ?? $"Series {ch.Series.Count + 1}";
                var cats = ser.Element(C + "cat")?.Descendants(C + "pt").OrderBy(pt => (int)Long(pt, "idx")).Select(pt => pt.Element(C + "v")?.Value ?? "").ToList() ?? [];
                var vals = ser.Element(C + "val")?.Descendants(C + "pt").OrderBy(pt => (int)Long(pt, "idx")).Select(pt => double.TryParse(pt.Element(C + "v")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0).ToList() ?? [];
                if (ch.Categories.Count == 0 && cats.Count > 0) ch.Categories = cats;
                ch.Series.Add(new ChartSeries { Name = name, Values = vals });
            }
            if (ch.Categories.Count == 0 && ch.Series.Count > 0) ch.Categories = Enumerable.Range(1, ch.Series.Max(s => s.Values.Count)).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToList();
            ch.ShowLegend = doc.Descendants(C + "legend").Any() && (ch.Series.Count > 1 || ch.Chart is ChartKind.Pie or ChartKind.Doughnut);
            ch.ShowValues = group.Descendants(C + "showVal").Any(v => v.Attribute("val")?.Value == "1");
            var fmt = group.Descendants(C + "formatCode").FirstOrDefault()?.Value;
            if (fmt != null && fmt.Contains('%')) ch.ValueFormat = "{0:0.#%}";
            return ch.Series.Count == 0 ? null : ch;
        }

        private SlideBackground? Background()
        {
            foreach (var (doc, part) in new[] { (_slide, _slidePath), (_layout, _layoutPath), (_master, _masterPath) })
            {
                var bg = doc?.Root?.Element(P + "cSld")?.Element(P + "bg");
                if (bg == null || part == null) continue;
                var bgPr = bg.Element(P + "bgPr");
                if (bgPr != null)
                {
                    if (bgPr.Element(A + "blipFill") is XElement bf && bf.Element(A + "blip")?.Attribute(R + "embed")?.Value is string rid && _pkg.Rels(part).TryGetValue(rid, out var rel) && _pkg.Bytes(rel.Target) is byte[] data)
                        return new SlideBackground { Kind = "Picture", MediaId = _p.AddMedia(data, Path.GetExtension(rel.Target)), Color = "bg", HideDecor = true };
                    if (bgPr.Element(A + "gradFill") is XElement gf)
                    {
                        var stops = gf.Descendants(A + "gs").ToList();
                        if (stops.Count >= 2)
                            return new SlideBackground { Kind = "Gradient", Color = Color(stops[0]) ?? "bg", Color2 = Color(stops[^1]) ?? "bg2", Angle = Dbl(gf.Element(A + "lin"), "ang", 5400000) / 60000, HideDecor = true };
                    }
                    if (bgPr.Element(A + "solidFill") is XElement sf && Color(sf) is string hex)
                        return hex.Equals(Theme.Background, StringComparison.OrdinalIgnoreCase) ? null : new SlideBackground { Kind = "Solid", Color = hex, HideDecor = true };
                }
                if (bg.Element(P + "bgRef") is XElement br && Color(br) is string refHex)
                    return refHex.Equals(Theme.Background, StringComparison.OrdinalIgnoreCase) ? null : new SlideBackground { Kind = "Solid", Color = refHex, HideDecor = true };
                return null;
            }
            return null;
        }

        private string Notes()
        {
            var notesPath = _pkg.RelOfType(_slidePath, "notesSlide");
            var doc = notesPath == null ? null : _pkg.Xml(notesPath);
            if (doc == null) return "";
            var body = doc.Descendants(P + "sp").FirstOrDefault(sp => sp.Descendants(P + "ph").Any(ph => (ph.Attribute("type")?.Value ?? "body") == "body"));
            if (body == null) return "";
            return string.Join("\n", body.Descendants(A + "p").Select(p => string.Concat(p.Descendants(A + "t").Select(t => t.Value)))).Trim();
        }

        private static void ReadTransition(XElement root, Slide slide)
        {
            var tr = root.Element(P + "transition") ?? root.Element(Mc + "AlternateContent")?.Elements().SelectMany(e => e.Elements()).FirstOrDefault(e => e.Name.LocalName == "transition");
            if (tr == null) return;
            var effect = tr.Elements().FirstOrDefault(e => e.Name.LocalName != "sndAc" && e.Name.LocalName != "extLst");
            slide.Transition = effect?.Name.LocalName switch
            {
                null => TransitionKind.None,
                "fade" or "dissolve" => TransitionKind.Fade,
                "push" or "cover" or "pull" or "slide" => TransitionKind.Push,
                "wipe" or "split" or "strips" or "wheel" or "reveal" => TransitionKind.Wipe,
                "zoom" or "newsflash" or "warp" => TransitionKind.Zoom,
                "morph" => TransitionKind.Morph,
                _ => TransitionKind.Fade,
            };
            string? durAttr = tr.Attributes().FirstOrDefault(a => a.Name.LocalName == "dur")?.Value;
            slide.TransitionDuration = durAttr != null && double.TryParse(durAttr, NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) ? Math.Round(ms / 1000, 2)
                : tr.Attribute("spd")?.Value switch { "fast" => 0.3, "slow" => 0.8, _ => 0.5 };
            if (tr.Attribute("advTm")?.Value is string adv && double.TryParse(adv, NumberStyles.Float, CultureInfo.InvariantCulture, out var after)) slide.AdvanceAfter = Math.Round(after / 1000, 2);
            if (tr.Attribute("advClick")?.Value is "0" or "false") slide.AdvanceOnClick = false;
        }
    }
}
