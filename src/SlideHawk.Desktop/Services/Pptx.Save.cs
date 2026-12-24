using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Windows.Media.Imaging;
using SlideHawk.Models;
using SlideHawk.Views;

namespace SlideHawk.Services;

/// <summary>
/// PowerPoint (.pptx) files, written and read directly as Open XML (a zip of XML parts). Saving keeps text boxes,
/// shapes, pictures and tables editable in PowerPoint, with the theme's colors and fonts, speaker notes, sections,
/// transitions and hidden slides. The slide background and theme decoration are saved as a background picture, and
/// charts as pictures.
/// </summary>
public static partial class Pptx
{
    private const double Emu = 9525; // EMUs per SlideHawk unit (96 per inch)
    private const string NsA = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string NsP = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string NsR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string NsRel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string RelBase = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Ns = $"xmlns:a=\"{NsA}\" xmlns:r=\"{NsR}\" xmlns:p=\"{NsP}\"";

    private static string X(string? s) => SecurityElement.Escape(s ?? "") ?? "";
    private static long E(double px) => (long)Math.Round(px * Emu);
    private static string I(double v) => v.ToString(CultureInfo.InvariantCulture);
    private static string Hex(System.Windows.Media.Color c) => $"{c.R:X2}{c.G:X2}{c.B:X2}";

    private sealed class Writer(ZipArchive zip)
    {
        public readonly List<string> ContentOverrides = [];
        public readonly HashSet<string> Extensions = [];
        public void Part(string path, string xml, string? contentType = null)
        {
            var e = zip.CreateEntry(path, CompressionLevel.Optimal);
            using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
            w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
            w.Write(xml);
            if (contentType != null) ContentOverrides.Add($"<Override PartName=\"/{path}\" ContentType=\"{contentType}\"/>");
        }
        public void Binary(string path, byte[] data)
        {
            var e = zip.CreateEntry(path, CompressionLevel.NoCompression);
            using var s = e.Open();
            s.Write(data);
            Extensions.Add(Path.GetExtension(path).TrimStart('.').ToLowerInvariant());
        }
        public static string Rels(IEnumerable<(string Id, string Type, string Target)> rels)
        {
            var sb = new StringBuilder($"<Relationships xmlns=\"{NsRel}\">");
            foreach (var (id, type, target) in rels) sb.Append($"<Relationship Id=\"{id}\" Type=\"{(type.StartsWith("http") ? type : RelBase + type)}\" Target=\"{X(target)}\"/>");
            return sb.Append("</Relationships>").ToString();
        }
    }

    private sealed class SlideRels
    {
        public readonly List<(string Id, string Type, string Target)> List = [];
        public string Add(string type, string target)
        {
            var id = "rId" + (List.Count + 1);
            List.Add((id, type, target));
            return id;
        }
    }

    public static void Save(Presentation p, string path)
    {
        var temp = path + ".saving";
        using (var fs = File.Create(temp))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var w = new Writer(zip);
            Write(p, w);
        }
        File.Move(temp, path, overwrite: true);
    }

    private static void Write(Presentation p, Writer w)
    {
        p.Renumber();
        var t = p.Theme;
        long cx = E(p.Width), cy = E(p.Height);
        int imageNo = 0;
        var mediaPaths = new Dictionary<string, string>(); // media id or "bg:<hash>" → ppt/media path

        string AddImage(byte[] data, string ext, string? key = null)
        {
            key ??= Ids.Hash(data);
            if (mediaPaths.TryGetValue(key, out var existing)) return existing;
            ext = ext.ToLowerInvariant() is ".jpg" or ".jpeg" ? ".jpeg" : ext.ToLowerInvariant() is ".gif" or ".bmp" or ".tif" or ".tiff" ? ext.ToLowerInvariant() : ".png";
            var name = $"ppt/media/image{++imageNo}{ext}";
            w.Binary(name, data);
            mediaPaths[key] = name;
            return name;
        }

        // ----- Slides -----
        for (int i = 0; i < p.Slides.Count; i++)
        {
            var s = p.Slides[i];
            var rels = new SlideRels();
            rels.Add("slideLayout", "../slideLayouts/slideLayout1.xml");
            var sb = new StringBuilder();
            sb.Append($"<p:sld {Ns}{(s.Hidden ? " show=\"0\"" : "")}><p:cSld>");
            // Background (with the theme's decoration) as a picture, so it looks the same in PowerPoint
            var bg = SlideImages.Png(SlideImages.RenderBackground(s, (int)Math.Min(2560, p.Width * 1.5)));
            var bgId = rels.Add("image", "../media/" + Path.GetFileName(AddImage(bg, ".png")));
            sb.Append($"<p:bg><p:bgPr><a:blipFill dpi=\"0\" rotWithShape=\"1\"><a:blip r:embed=\"{bgId}\"/><a:srcRect/><a:stretch><a:fillRect/></a:stretch></a:blipFill><a:effectLst/></p:bgPr></p:bg>");
            sb.Append("<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>");
            int shapeId = 2;
            bool titleUsed = false;
            foreach (var e in s.Elements)
            {
                int id = shapeId++;
                switch (e)
                {
                    case ShapeElement sh: sb.Append(ShapeXml(sh, id, t)); break;
                    case TextFrame tf:
                        bool asTitle = tf.Role == "title" && !titleUsed;
                        titleUsed |= asTitle;
                        sb.Append(TextXml(tf, id, t, asTitle));
                        break;
                    case PictureElement pic:
                        byte[]? data = p.MediaData(pic.MediaId);
                        string ext = pic.MediaId != null && p.Media.TryGetValue(pic.MediaId, out var m) ? m.Extension : ".png";
                        if (data == null && pic.Illustration != PictureKind.None) { data = SlideImages.Png(SlideImages.RenderElement(pic, p)); ext = ".png"; }
                        if (data == null) break;
                        var rid = rels.Add("image", "../media/" + Path.GetFileName(AddImage(data, ext, pic.Illustration != PictureKind.None && pic.MediaId == null ? null : pic.MediaId)));
                        sb.Append(PictureXml(pic, id, rid, t, data, pic.MediaId == null && pic.Illustration != PictureKind.None));
                        break;
                    case TableElement tb: sb.Append(TableXml(tb, id, t)); break;
                    case ChartElement ch:
                        var png = SlideImages.Png(SlideImages.RenderElement(ch, p, 2));
                        var crid = rels.Add("image", "../media/" + Path.GetFileName(AddImage(png, ".png")));
                        var asPic = new PictureElement { X = ch.X, Y = ch.Y, W = ch.W, H = ch.H, Rotation = ch.Rotation, Name = string.IsNullOrEmpty(ch.Name) ? "Chart" : ch.Name, AltText = string.IsNullOrEmpty(ch.AltText) ? ChartDescription(ch) : ch.AltText, Fit = PictureFit.Stretch };
                        sb.Append(PictureXml(asPic, id, crid, t, png, false));
                        break;
                    case MediaClip mc:
                        // Videos and sounds go into PowerPoint files as their poster picture for now
                        var mpng = SlideImages.Png(SlideImages.RenderElement(mc, p, 1));
                        var mrid = rels.Add("image", "../media/" + Path.GetFileName(AddImage(mpng, ".png")));
                        var mpic = new PictureElement { X = mc.X, Y = mc.Y, W = mc.W, H = mc.H, Rotation = mc.Rotation, Name = mc.DisplayName, AltText = string.IsNullOrEmpty(mc.AltText) ? $"{mc.KindName}: {mc.FileName}" : mc.AltText, Fit = PictureFit.Stretch };
                        sb.Append(PictureXml(mpic, id, mrid, t, mpng, false));
                        break;
                }
            }
            sb.Append("</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>");
            sb.Append(TransitionXml(s));
            sb.Append("</p:sld>");

            if (!string.IsNullOrWhiteSpace(s.Notes))
            {
                rels.Add("notesSlide", $"../notesSlides/notesSlide{i + 1}.xml");
                w.Part($"ppt/notesSlides/notesSlide{i + 1}.xml", NotesXml(s.Notes), "application/vnd.openxmlformats-officedocument.presentationml.notesSlide+xml");
                w.Part($"ppt/notesSlides/_rels/notesSlide{i + 1}.xml.rels", Writer.Rels([("rId1", "notesMaster", "../notesMasters/notesMaster1.xml"), ("rId2", "slide", $"../slides/slide{i + 1}.xml")]));
            }
            w.Part($"ppt/slides/slide{i + 1}.xml", sb.ToString(), "application/vnd.openxmlformats-officedocument.presentationml.slide+xml");
            w.Part($"ppt/slides/_rels/slide{i + 1}.xml.rels", Writer.Rels(rels.List));
        }

        // ----- Theme, master, layout, notes master -----
        w.Part("ppt/theme/theme1.xml", ThemeXml(t), "application/vnd.openxmlformats-officedocument.theme+xml");
        w.Part("ppt/theme/theme2.xml", ThemeXml(t), "application/vnd.openxmlformats-officedocument.theme+xml");
        w.Part("ppt/slideMasters/slideMaster1.xml", MasterXml(p), "application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml");
        w.Part("ppt/slideMasters/_rels/slideMaster1.xml.rels", Writer.Rels([("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml"), ("rId2", "theme", "../theme/theme1.xml")]));
        w.Part("ppt/slideLayouts/slideLayout1.xml", LayoutXml(p), "application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml");
        w.Part("ppt/slideLayouts/_rels/slideLayout1.xml.rels", Writer.Rels([("rId1", "slideMaster", "../slideMasters/slideMaster1.xml")]));
        w.Part("ppt/notesMasters/notesMaster1.xml", NotesMasterXml(), "application/vnd.openxmlformats-officedocument.presentationml.notesMaster+xml");
        w.Part("ppt/notesMasters/_rels/notesMaster1.xml.rels", Writer.Rels([("rId1", "theme", "../theme/theme2.xml")]));

        // ----- Presentation -----
        var presRels = new List<(string, string, string)> { ("rId1", "slideMaster", "slideMasters/slideMaster1.xml"), ("rId2", "notesMaster", "notesMasters/notesMaster1.xml"), ("rId3", "theme", "theme/theme1.xml"), ("rId4", "presProps", "presProps.xml"), ("rId5", "viewProps", "viewProps.xml"), ("rId6", "tableStyles", "tableStyles.xml") };
        var pres = new StringBuilder($"<p:presentation {Ns} saveSubsetFonts=\"1\">");
        pres.Append("<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>");
        pres.Append("<p:notesMasterIdLst><p:notesMasterId r:id=\"rId2\"/></p:notesMasterIdLst>");
        if (p.Slides.Count > 0)
        {
            pres.Append("<p:sldIdLst>");
            for (int i = 0; i < p.Slides.Count; i++)
            {
                string rid = "rId" + (100 + i);
                presRels.Add((rid, "slide", $"slides/slide{i + 1}.xml"));
                pres.Append($"<p:sldId id=\"{256 + i}\" r:id=\"{rid}\"/>");
            }
            pres.Append("</p:sldIdLst>");
        }
        pres.Append($"<p:sldSz cx=\"{cx}\" cy=\"{cy}\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/>");
        pres.Append("<p:defaultTextStyle><a:lvl1pPr><a:defRPr sz=\"1800\"/></a:lvl1pPr></p:defaultTextStyle>");
        if (p.HasSections)
        {
            pres.Append("<p:extLst><p:ext uri=\"{521415D9-36F7-43E2-AB2F-B90AF26B5E84}\"><p14:sectionLst xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\">");
            foreach (var group in p.Sections)
            {
                pres.Append($"<p14:section name=\"{X(group.Key)}\" id=\"{{{Guid.NewGuid().ToString().ToUpperInvariant()}}}\"><p14:sldIdLst>");
                foreach (var s in group) pres.Append($"<p14:sldId id=\"{256 + s.Index}\"/>");
                pres.Append("</p14:sldIdLst></p14:section>");
            }
            pres.Append("</p14:sectionLst></p:ext></p:extLst>");
        }
        pres.Append("</p:presentation>");
        w.Part("ppt/presentation.xml", pres.ToString(), "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml");
        w.Part("ppt/_rels/presentation.xml.rels", Writer.Rels(presRels));
        w.Part("ppt/presProps.xml", $"<p:presentationPr {Ns}>{(p.Loop ? "<p:showPr loop=\"1\" showNarration=\"1\"><p:present/><p:sldAll/><p:penClr><a:prstClr val=\"red\"/></p:penClr></p:showPr>" : "")}</p:presentationPr>", "application/vnd.openxmlformats-officedocument.presentationml.presProps+xml");
        w.Part("ppt/viewProps.xml", $"<p:viewPr {Ns}><p:normalViewPr><p:restoredLeft sz=\"15620\"/><p:restoredTop sz=\"94660\"/></p:normalViewPr><p:gridSpacing cx=\"76200\" cy=\"76200\"/></p:viewPr>", "application/vnd.openxmlformats-officedocument.presentationml.viewProps+xml");
        w.Part("ppt/tableStyles.xml", $"<a:tblStyleLst xmlns:a=\"{NsA}\" def=\"{{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}}\"/>", "application/vnd.openxmlformats-officedocument.presentationml.tableStyles+xml");

        // ----- Package -----
        w.Part("docProps/core.xml",
            "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">" +
            $"<dc:title>{X(p.Title)}</dc:title><dc:creator>{X(p.Author)}</dc:creator><dc:description>{X(p.Description)}</dc:description>" +
            $"<dcterms:created xsi:type=\"dcterms:W3CDTF\">{p.Created.ToUniversalTime():yyyy-MM-ddTHH:mm:ssZ}</dcterms:created><dcterms:modified xsi:type=\"dcterms:W3CDTF\">{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}</dcterms:modified></cp:coreProperties>",
            "application/vnd.openxmlformats-package.core-properties+xml");
        w.Part("docProps/app.xml", $"<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><Application>SlideHawk</Application><Slides>{p.Slides.Count}</Slides><Notes>{p.Slides.Count(s => !string.IsNullOrWhiteSpace(s.Notes))}</Notes><HiddenSlides>{p.Slides.Count(s => s.Hidden)}</HiddenSlides><Company>Bytehawk Studio</Company></Properties>",
            "application/vnd.openxmlformats-officedocument.extended-properties+xml");
        w.Part("_rels/.rels", Writer.Rels([("rId1", "officeDocument", "ppt/presentation.xml"), ("rId2", "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml"), ("rId3", "extended-properties", "docProps/app.xml")]));

        var ct = new StringBuilder("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
        ct.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>");
        foreach (var ext in w.Extensions)
            ct.Append($"<Default Extension=\"{ext}\" ContentType=\"{ext switch { "jpeg" or "jpg" => "image/jpeg", "gif" => "image/gif", "bmp" => "image/bmp", "tif" or "tiff" => "image/tiff", _ => "image/png" }}\"/>");
        foreach (var o in w.ContentOverrides) ct.Append(o);
        ct.Append("</Types>");
        w.Part("[Content_Types].xml", ct.ToString());
    }

    // ----- Shapes and text -----

    private static string Xfrm(SlideElement e, string tag = "a:xfrm")
    {
        string rot = e.Rotation != 0 ? $" rot=\"{(long)Math.Round(e.Rotation * 60000)}\"" : "";
        string flip = (e.FlipH ? " flipH=\"1\"" : "") + (e.FlipV ? " flipV=\"1\"" : "");
        return $"<{tag}{rot}{flip}><a:off x=\"{E(e.X)}\" y=\"{E(e.Y)}\"/><a:ext cx=\"{E(Math.Max(0, e.W))}\" cy=\"{E(Math.Max(0, e.H))}\"/></{tag}>";
    }

    private static string Fill(string? color, DeckTheme t, double opacity = 1)
    {
        if (color == null) return "<a:noFill/>";
        var c = ColorTokens.Resolve(color, t);
        string alpha = opacity < 1 ? $"<a:alpha val=\"{(int)Math.Round(opacity * 100000)}\"/>" : "";
        return $"<a:solidFill><a:srgbClr val=\"{Hex(c)}\">{alpha}</a:srgbClr></a:solidFill>";
    }

    private static string Line(string? color, double width, DeckTheme t, bool arrow = false)
    {
        if (color == null || width <= 0) return "<a:ln><a:noFill/></a:ln>";
        return $"<a:ln w=\"{E(width)}\" cap=\"rnd\">{Fill(color, t)}<a:round/>{(arrow ? "<a:tailEnd type=\"triangle\" w=\"med\" len=\"med\"/>" : "")}</a:ln>";
    }

    private static string Preset(ShapeKind k) => k switch
    {
        ShapeKind.RoundRect => "roundRect",
        ShapeKind.Ellipse => "ellipse",
        ShapeKind.Triangle => "triangle",
        ShapeKind.RightTriangle => "rtTriangle",
        ShapeKind.Diamond => "diamond",
        ShapeKind.Parallelogram => "parallelogram",
        ShapeKind.Trapezoid => "trapezoid",
        ShapeKind.Pentagon => "pentagon",
        ShapeKind.Hexagon => "hexagon",
        ShapeKind.Octagon => "octagon",
        ShapeKind.Star5 => "star5",
        ShapeKind.Star8 => "star8",
        ShapeKind.Heart => "heart",
        ShapeKind.Plus => "plus",
        ShapeKind.ArrowRight => "rightArrow",
        ShapeKind.ArrowLeft => "leftArrow",
        ShapeKind.ArrowUp => "upArrow",
        ShapeKind.ArrowDown => "downArrow",
        ShapeKind.ArrowLeftRight => "leftRightArrow",
        ShapeKind.Chevron => "chevron",
        ShapeKind.Callout => "wedgeRoundRectCallout",
        ShapeKind.Cloud => "cloud",
        ShapeKind.Line or ShapeKind.Arrow => "line",
        _ => "rect",
    };

    private static string ShapeXml(ShapeElement s, int id, DeckTheme t)
    {
        var sb = new StringBuilder();
        string name = X(string.IsNullOrEmpty(s.Name) ? s.KindName : s.Name);
        string descr = string.IsNullOrEmpty(s.AltText) ? "" : $" descr=\"{X(s.AltText)}\"";
        var copy = (ShapeElement)SlideFactory.CloneElement(s);
        if (s.IsLine && s.LineUp) copy.FlipV = !copy.FlipV;
        sb.Append($"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"{name}\"{descr}/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>{Xfrm(copy)}");
        string av = s.Shape == ShapeKind.RoundRect ? $"<a:gd name=\"adj\" fmla=\"val {(int)Math.Round(Math.Clamp(s.Adjust, 0, 0.5) * 100000)}\"/>" : "";
        sb.Append($"<a:prstGeom prst=\"{Preset(s.Shape)}\"><a:avLst>{av}</a:avLst></a:prstGeom>");
        if (s.IsLine) sb.Append("<a:noFill/>" + Line(s.Line ?? s.Fill ?? "accent", Math.Max(1, s.LineWidth), t, s.Shape == ShapeKind.Arrow));
        else sb.Append(Fill(s.Fill, t, s.Opacity) + Line(s.Line, s.LineWidth, t));
        if (s.Shadow) sb.Append(ShadowXml());
        sb.Append("</p:spPr>");
        if (!s.IsLine) sb.Append(TextBodyXml(s, t));
        sb.Append("</p:sp>");
        return sb.ToString();
    }

    private static string ShadowXml() => "<a:effectLst><a:outerShdw blurRad=\"342900\" dist=\"76200\" dir=\"5400000\" algn=\"t\" rotWithShape=\"0\"><a:prstClr val=\"black\"><a:alpha val=\"30000\"/></a:prstClr></a:outerShdw></a:effectLst>";

    private static string TextXml(TextFrame tf, int id, DeckTheme t, bool asTitle)
    {
        string name = X(string.IsNullOrEmpty(tf.Name) ? tf.KindName : tf.Name);
        string descr = string.IsNullOrEmpty(tf.AltText) ? "" : $" descr=\"{X(tf.AltText)}\"";
        string nv = asTitle ? "<p:nvPr><p:ph type=\"title\"/></p:nvPr>" : "<p:nvPr/>";
        string cnv = asTitle ? "<p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr>" : "<p:cNvSpPr txBox=\"1\"/>";
        var sb = new StringBuilder($"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"{name}\"{descr}/>{cnv}{nv}</p:nvSpPr><p:spPr>{Xfrm(tf)}<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>");
        sb.Append(Fill(tf.Fill, t, tf.Opacity) + Line(tf.Line, tf.LineWidth, t));
        if (tf.Shadow && tf.Fill != null) sb.Append(ShadowXml());
        sb.Append("</p:spPr>");
        sb.Append(TextBodyXml(tf, t));
        sb.Append("</p:sp>");
        return sb.ToString();
    }

    private static string TextBodyXml(TextFrame tf, DeckTheme t)
    {
        // Text that SlideHawk shrinks to fit is saved at the size it shows, so PowerPoint looks the same.
        double fit = SlideRenderer.FitScale(tf, t);
        string anchor = tf.Anchor switch { TextAnchor.Middle => "ctr", TextAnchor.Bottom => "b", _ => "t" };
        long ins = E(tf.Padding);
        var sb = new StringBuilder($"<p:txBody><a:bodyPr wrap=\"square\" lIns=\"{ins}\" tIns=\"{ins}\" rIns=\"{ins}\" bIns=\"{ins}\" rtlCol=\"0\" anchor=\"{anchor}\">{(tf.AutoFit ? "<a:normAutofit/>" : "<a:noAutofit/>")}</a:bodyPr><a:lstStyle/>");
        var font = SlideRenderer.Font(tf.Font, t).Source.Split(',')[0].Trim();
        int number = 0;
        foreach (var para in tf.Paragraphs.Count == 0 ? new List<TextPara> { new() } : tf.Paragraphs)
        {
            double size = para.Runs.Select(r => r.Size ?? tf.FontSize).DefaultIfEmpty(tf.FontSize).Max() * fit;
            string algn = para.Align switch { TextAlign.Center => "ctr", TextAlign.Right => "r", TextAlign.Justify => "just", _ => "l" };
            long marL = E(para.Level * size * 1.3 + (para.Bullet == BulletKind.None ? 0 : size * (para.Bullet == BulletKind.Number ? 1.55 : 1.15)));
            long indent = para.Bullet == BulletKind.None ? 0 : -E(size * (para.Bullet == BulletKind.Number ? 1.55 : 1.15));
            sb.Append($"<a:p><a:pPr marL=\"{marL}\" indent=\"{indent}\" algn=\"{algn}\"{(para.Level > 0 ? $" lvl=\"{Math.Min(8, para.Level)}\"" : "")}>");
            sb.Append($"<a:lnSpc><a:spcPct val=\"{(int)Math.Round(para.LineSpacing / 1.2 * 100000)}\"/></a:lnSpc>");
            sb.Append($"<a:spcAft><a:spcPts val=\"{(int)Math.Round(para.SpaceAfter * size * 0.75 * 100)}\"/></a:spcAft>");
            var accent = Hex(ColorTokens.Resolve("accent", t));
            if (para.Bullet == BulletKind.Bullet) { sb.Append($"<a:buClr><a:srgbClr val=\"{accent}\"/></a:buClr><a:buSzPct val=\"80000\"/><a:buFont typeface=\"Arial\"/><a:buChar char=\"{(para.Level % 2 == 0 ? "•" : "–")}\"/>"); number = 0; }
            else if (para.Bullet == BulletKind.Number) { sb.Append($"<a:buClr><a:srgbClr val=\"{accent}\"/></a:buClr><a:buFont typeface=\"+mj-lt\"/><a:buAutoNum type=\"arabicPeriod\"/>"); number++; }
            else { sb.Append("<a:buNone/>"); number = 0; }
            sb.Append("</a:pPr>");
            foreach (var r in para.Runs)
            {
                if (r.Text.Length == 0) continue;
                sb.Append($"<a:r>{RunProps(r, tf, t, fit, font, "a:rPr")}<a:t>{X(r.Text)}</a:t></a:r>");
            }
            var endRun = para.Runs.LastOrDefault() ?? new TextRun();
            sb.Append(RunProps(endRun, tf, t, fit, font, "a:endParaRPr"));
            sb.Append("</a:p>");
        }
        sb.Append("</p:txBody>");
        return sb.ToString();
    }

    private static string RunProps(TextRun r, TextFrame tf, DeckTheme t, double fit, string elementFont, string tag)
    {
        double px = (r.Size ?? tf.FontSize) * fit;
        int sz = (int)Math.Round(px * 0.75 * 100);
        bool bold = r.Bold || tf.Bold, italic = r.Italic || tf.Italic;
        string attrs = $" lang=\"en-US\" sz=\"{Math.Clamp(sz, 100, 400000)}\"{(bold ? " b=\"1\"" : " b=\"0\"")}{(italic ? " i=\"1\"" : "")}{(r.Underline ? " u=\"sng\"" : "")}{(r.Strike ? " strike=\"sngStrike\"" : "")} dirty=\"0\"";
        var color = ColorTokens.Resolve(r.Color ?? tf.Color, t);
        string font = r.Font != null ? SlideRenderer.Font(r.Font, t).Source.Split(',')[0].Trim() : elementFont;
        return $"<{tag}{attrs}><a:solidFill><a:srgbClr val=\"{Hex(color)}\"/></a:solidFill><a:latin typeface=\"{X(font)}\"/><a:cs typeface=\"{X(font)}\"/></{tag}>";
    }

    private static string PictureXml(PictureElement pic, int id, string rid, DeckTheme t, byte[] data, bool illustration)
    {
        string name = X(string.IsNullOrEmpty(pic.Name) ? "Picture" : pic.Name);
        string descr = string.IsNullOrEmpty(pic.AltText) ? "" : $" descr=\"{X(pic.AltText)}\"";
        string crop = "";
        if (pic.Fit == PictureFit.Crop || illustration)
        {
            // What "fill the box" cuts off, as PowerPoint's crop rectangle
            try
            {
                var dec = BitmapDecoder.Create(new MemoryStream(data), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                double iw = dec.Frames[0].PixelWidth, ih = dec.Frames[0].PixelHeight;
                double boxRatio = pic.W / Math.Max(1, pic.H), imgRatio = iw / Math.Max(1, ih);
                if (imgRatio > boxRatio)
                {
                    int cut = (int)Math.Round((1 - boxRatio / imgRatio) / 2 * 100000);
                    crop = $"<a:srcRect l=\"{cut}\" r=\"{cut}\"/>";
                }
                else if (imgRatio < boxRatio)
                {
                    int cut = (int)Math.Round((1 - imgRatio / boxRatio) / 2 * 100000);
                    crop = $"<a:srcRect t=\"{cut}\" b=\"{cut}\"/>";
                }
            }
            catch { }
        }
        var sb = new StringBuilder($"<p:pic><p:nvPicPr><p:cNvPr id=\"{id}\" name=\"{name}\"{descr}/><p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr><p:nvPr/></p:nvPicPr>");
        sb.Append($"<p:blipFill><a:blip r:embed=\"{rid}\"/>{crop}<a:stretch><a:fillRect/></a:stretch></p:blipFill>");
        sb.Append($"<p:spPr>{Xfrm(pic)}");
        if (pic.CornerRadius > 0)
            sb.Append($"<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val {(int)Math.Round(Math.Clamp(pic.CornerRadius / Math.Max(1, Math.Min(pic.W, pic.H)), 0, 0.5) * 100000)}\"/></a:avLst></a:prstGeom>");
        else sb.Append("<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>");
        sb.Append(Line(pic.Line, pic.LineWidth, t));
        if (pic.Shadow) sb.Append(ShadowXml());
        sb.Append("</p:spPr></p:pic>");
        return sb.ToString();
    }

    private static string TableXml(TableElement tb, int id, DeckTheme t)
    {
        int rows = Math.Max(1, tb.Rows), cols = Math.Max(1, tb.Cols);
        long colW = E(tb.W / cols), rowH = E(tb.H / rows);
        var accent = ColorTokens.Resolve(tb.Accent, t, "accent");
        bool darkAccent = accent.R * 0.299 + accent.G * 0.587 + accent.B * 0.114 < 165;
        var sb = new StringBuilder($"<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"{id}\" name=\"{X(string.IsNullOrEmpty(tb.Name) ? "Table" : tb.Name)}\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>");
        sb.Append($"<p:xfrm><a:off x=\"{E(tb.X)}\" y=\"{E(tb.Y)}\"/><a:ext cx=\"{colW * cols}\" cy=\"{rowH * rows}\"/></p:xfrm>");
        sb.Append($"<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblPr firstRow=\"{(tb.HeaderRow ? 1 : 0)}\" firstCol=\"{(tb.FirstColumn ? 1 : 0)}\" bandRow=\"{(tb.Banded ? 1 : 0)}\"/><a:tblGrid>");
        for (int c = 0; c < cols; c++) sb.Append($"<a:gridCol w=\"{colW}\"/>");
        sb.Append("</a:tblGrid>");
        int sz = (int)Math.Round(tb.FontSize * 0.75 * 100);
        string font = X(t.BodyFont.Split(',')[0].Trim());
        for (int r = 0; r < rows; r++)
        {
            sb.Append($"<a:tr h=\"{rowH}\">");
            for (int c = 0; c < cols; c++)
            {
                bool header = tb.HeaderRow && r == 0;
                bool bold = header || tb.FirstColumn && c == 0;
                string textColor = header ? (darkAccent ? "FFFFFF" : Hex(ColorTokens.Resolve("text", t))) : Hex(ColorTokens.Resolve("text", t));
                string fill = header ? Hex(accent) : tb.Banded && (r - (tb.HeaderRow ? 1 : 0)) % 2 == 0 ? Hex(ColorTokens.Resolve("surface", t)) : Hex(ColorTokens.Resolve("bg", t));
                sb.Append($"<a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\" sz=\"{sz}\" b=\"{(bold ? 1 : 0)}\" dirty=\"0\"><a:solidFill><a:srgbClr val=\"{textColor}\"/></a:solidFill><a:latin typeface=\"{font}\"/></a:rPr><a:t>{X(tb.Cell(r, c))}</a:t></a:r></a:p></a:txBody>");
                string border = $"<a:solidFill><a:srgbClr val=\"{Hex(ColorTokens.Resolve("muted", t))}\"><a:alpha val=\"40000\"/></a:srgbClr></a:solidFill>";
                sb.Append($"<a:tcPr anchor=\"ctr\"><a:lnL w=\"9525\">{border}</a:lnL><a:lnR w=\"9525\">{border}</a:lnR><a:lnT w=\"9525\">{border}</a:lnT><a:lnB w=\"9525\">{border}</a:lnB><a:solidFill><a:srgbClr val=\"{fill}\"/></a:solidFill></a:tcPr></a:tc>");
            }
            sb.Append("</a:tr>");
        }
        sb.Append("</a:tbl></a:graphicData></a:graphic></p:graphicFrame>");
        return sb.ToString();
    }

    private static string ChartDescription(ChartElement ch)
    {
        var parts = ch.Categories.Select((c, i) => $"{c}: {string.Join(", ", ch.Series.Select(s => i < s.Values.Count ? ch.Format(s.Values[i]) : ""))}");
        return $"{ch.Chart} chart. " + string.Join("; ", parts);
    }

    private static string TransitionXml(Slide s)
    {
        if (s.Transition == TransitionKind.None && s.AdvanceAfter == null) return "";
        string spd = s.TransitionDuration <= 0.35 ? "fast" : s.TransitionDuration >= 0.75 ? "slow" : "med";
        string adv = s.AdvanceAfter is double sec ? $" advTm=\"{(int)Math.Round(sec * 1000)}\"" : "";
        string click = s.AdvanceOnClick ? "" : " advClick=\"0\"";
        string effect = s.Transition switch
        {
            TransitionKind.Push => "<p:push dir=\"u\"/>",
            TransitionKind.Wipe => "<p:wipe dir=\"r\"/>",
            TransitionKind.Zoom => "<p:zoom/>",
            TransitionKind.Fade or TransitionKind.Morph => "<p:fade/>",
            _ => "",
        };
        return $"<p:transition spd=\"{spd}\"{click}{adv}>{effect}</p:transition>";
    }

    private static string NotesXml(string notes)
    {
        var sb = new StringBuilder($"<p:notes {Ns}><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>");
        sb.Append("<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Slide Image Placeholder 1\"/><p:cNvSpPr><a:spLocks noGrp=\"1\" noRot=\"1\" noChangeAspect=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"sldImg\"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"685800\" y=\"1143000\"/><a:ext cx=\"5486400\" cy=\"3086100\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:sp>");
        sb.Append("<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Notes Placeholder 2\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"body\" idx=\"1\"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"685800\" y=\"4400550\"/><a:ext cx=\"5486400\" cy=\"3600450\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr><p:txBody><a:bodyPr/><a:lstStyle/>");
        foreach (var line in notes.Replace("\r\n", "\n").Split('\n'))
            sb.Append(line.Length == 0 ? "<a:p><a:endParaRPr lang=\"en-US\" dirty=\"0\"/></a:p>" : $"<a:p><a:r><a:rPr lang=\"en-US\" dirty=\"0\"/><a:t>{X(line)}</a:t></a:r></a:p>");
        sb.Append("</p:txBody></p:sp></p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:notes>");
        return sb.ToString();
    }

    private const string ClrMap = "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>";
    private const string GroupProps = "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    private static string TitlePlaceholder(Presentation p) =>
        $"<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Title Placeholder 1\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{E(96)}\" y=\"{E(62)}\"/><a:ext cx=\"{E(p.Width - 192)}\" cy=\"{E(100)}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr><p:txBody><a:bodyPr anchor=\"b\"><a:normAutofit/></a:bodyPr><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Click to edit Master title style</a:t></a:r></a:p></p:txBody></p:sp>";

    private static string MasterXml(Presentation p) =>
        $"<p:sldMaster {Ns}><p:cSld><p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg><p:spTree>{GroupProps}{TitlePlaceholder(p)}</p:spTree></p:cSld>{ClrMap}" +
        "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst>" +
        "<p:txStyles><p:titleStyle><a:lvl1pPr algn=\"l\"><a:defRPr sz=\"4400\" b=\"1\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mj-lt\"/></a:defRPr></a:lvl1pPr></p:titleStyle>" +
        "<p:bodyStyle><a:lvl1pPr><a:defRPr sz=\"2800\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mn-lt\"/></a:defRPr></a:lvl1pPr></p:bodyStyle>" +
        "<p:otherStyle><a:lvl1pPr><a:defRPr sz=\"1800\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill></a:defRPr></a:lvl1pPr></p:otherStyle></p:txStyles></p:sldMaster>";

    private static string LayoutXml(Presentation p) =>
        $"<p:sldLayout {Ns} type=\"titleOnly\" preserve=\"1\"><p:cSld name=\"Title Only\"><p:spTree>{GroupProps}{TitlePlaceholder(p)}</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>";

    private static string NotesMasterXml() =>
        $"<p:notesMaster {Ns}><p:cSld><p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg><p:spTree>{GroupProps}</p:spTree></p:cSld>{ClrMap}</p:notesMaster>";

    private static string ThemeXml(DeckTheme t)
    {
        string C(string token) => Hex(ColorTokens.Resolve(token, t));
        string Font(string list) => X(list.Split(',')[0].Trim());
        // Light text on a dark background maps the theme's dark/light slots the other way round
        string dk1 = t.IsDark ? C("bg") : C("text"), lt1 = t.IsDark ? C("text") : C("bg");
        return $"<a:theme xmlns:a=\"{NsA}\" name=\"{X(t.Name)}\"><a:themeElements><a:clrScheme name=\"{X(t.Name)}\">" +
            $"<a:dk1><a:srgbClr val=\"{dk1}\"/></a:dk1><a:lt1><a:srgbClr val=\"{lt1}\"/></a:lt1><a:dk2><a:srgbClr val=\"{C("muted")}\"/></a:dk2><a:lt2><a:srgbClr val=\"{C("surface")}\"/></a:lt2>" +
            $"<a:accent1><a:srgbClr val=\"{C("accent")}\"/></a:accent1><a:accent2><a:srgbClr val=\"{C("accent2")}\"/></a:accent2><a:accent3><a:srgbClr val=\"{C("accent-35")}\"/></a:accent3><a:accent4><a:srgbClr val=\"{C("accent2-35")}\"/></a:accent4><a:accent5><a:srgbClr val=\"{C("accent+45")}\"/></a:accent5><a:accent6><a:srgbClr val=\"{C("muted")}\"/></a:accent6>" +
            $"<a:hlink><a:srgbClr val=\"{C("accent")}\"/></a:hlink><a:folHlink><a:srgbClr val=\"{C("accent2")}\"/></a:folHlink></a:clrScheme>" +
            $"<a:fontScheme name=\"{X(t.Name)}\"><a:majorFont><a:latin typeface=\"{Font(t.TitleFont)}\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:majorFont><a:minorFont><a:latin typeface=\"{Font(t.BodyFont)}\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme>" +
            "<a:fmtScheme name=\"Office\"><a:fillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:fillStyleLst>" +
            "<a:lnStyleLst><a:ln w=\"6350\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln><a:ln w=\"12700\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln><a:ln w=\"19050\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln></a:lnStyleLst>" +
            "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>" +
            "<a:bgFillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:bgFillStyleLst></a:fmtScheme>" +
            "</a:themeElements><a:objectDefaults/><a:extraClrSchemeLst/></a:theme>";
    }
}
