using PdfInspector.Domain.Model;

namespace PdfInspector.Domain.Analysis
{
    public class ItemsCollector
    {
        public float JoinTolerance = 1.0f;
        public float CollinearityTolerance = 0.9f; // Y or X diff allowed
        public float minRectangleWidth = 5.0f;
        public float minRectangleHeight = 5.0f;
        public float minLineLength = 5.0f;

        public PdfTemplate template;

        public ItemsCollector(PdfTemplate template, int pageNumber)
        {
            this.template = template;
            this.pageNumber = pageNumber;
        }

        public int pageNumber { get; set; }

        public string GetTexts(List<TextSpan> spans, int pageNumber)
        {
            this.pageNumber = pageNumber;
            return GetTexts(spans);
        }

        public string GetShapes(List<CapturedShape> shapes, int pageNumber)
        {
            this.pageNumber = pageNumber;
            return GetShapes(shapes);
        }

        public string ConsolidateLines(int pageNumber)
        {
            this.pageNumber = pageNumber;
            return ConsolidateLines();
        }

        public string FindRectangles(int pageNumber)
        {
            this.pageNumber = pageNumber;
            return FindRectangles();
        }

        public string GetTexts(List<TextSpan> spans)
        {
            List<Element> pageItems = template.ForPage(pageNumber);

            // Create/reuse the system sections
            Element sysText = SystemSectionManager.GetOrCreate(template, pageNumber, RetrievalKind.TextBounds, template.GetPage(pageNumber).Size);

            // Add entities under the appropriate section
            foreach (TextSpan t in spans)
            {
                // tiny filter to skip noise
                float w = Math.Abs(t.Right - t.Left);
                float h = Math.Abs(t.Top - t.Bottom);
                if (w < 2 || h < 2) continue; // tweak thresholds as you like

                Element r = new Element
                {
                    Left = t.Left,
                    Right = t.Right,
                    Top = t.Top,
                    Bottom = t.Bottom,
                    // Use a short display name; you can keep full text in Props later if needed
                    Name = MakeShortName(t.Text),
                    Type = ElementType.Value,           // or Placeholder – your choice
                    ParentId = sysText.Id,                 // you can auto-assign later
                    Props = new ElementProps(),
                    PageNumber = pageNumber
                };

                RoundToInt(r);               // optional: snap to “grid” as you prefer
                //EnsureUniqueNameScoped(pageItems, r);
                pageItems.Add(r);
            }
            //return pageItems;
            string result = $"Found {spans.Count} new texts.";
            return result;
        }

        public string GetShapes(List<CapturedShape> shapes)
        {
            List<Element> pageItems = template.ForPage(pageNumber);

            int LineHcount = shapes.Count(s => s.Kind == ShapeKind.LineH);
            int LineVcount = shapes.Count(s => s.Kind == ShapeKind.LineV);
            int RectCount = shapes.Count(s => s.Kind == ShapeKind.Rectangle);
            string sectionId = string.Empty;
            string shapeName = string.Empty;
            RetrievalKind retrievalKind = RetrievalKind.None;
            ElementType rectType = ElementType.Rectangle;

            // Create/reuse the three system sections
            Element sysH = SystemSectionManager.GetOrCreate(template, pageNumber, RetrievalKind.LineH, template.GetPage(pageNumber).Size);
            Element sysV = SystemSectionManager.GetOrCreate(template, pageNumber, RetrievalKind.LineV, template.GetPage(pageNumber).Size);
            Element sysR = SystemSectionManager.GetOrCreate(template, pageNumber, RetrievalKind.Rectangle, template.GetPage(pageNumber).Size);

            // Add entities under the appropriate section
            foreach (CapturedShape sh in shapes)
            {
                switch (sh.Kind)
                {
                    case ShapeKind.LineH:
                        sectionId = sysH.Id;
                        shapeName = "HLine"+ LineHcount.ToString("000");
                        retrievalKind = RetrievalKind.LineH;
                        rectType = ElementType.HorizontalLine;
                        LineHcount++;
                        break;
                    case ShapeKind.LineV:
                        sectionId = sysV.Id;
                        shapeName = "VLine"+ LineVcount.ToString("000");
                        retrievalKind = RetrievalKind.LineV;
                        rectType = ElementType.VerticalLine;
                        LineVcount++;
                        break;
                    case ShapeKind.Rectangle:
                        sectionId = sysR.Id;
                        shapeName = "Rectangle"+ RectCount.ToString("000");
                        retrievalKind = RetrievalKind.Rectangle;
                        rectType = ElementType.Rectangle;
                        RectCount++;
                        break;
                    default:
                        continue;
                }
                Element item = new Element
                {
                    Left = sh.Bounds.Left,
                    Right = sh.Bounds.Right,
                    Bottom = sh.Bounds.Top,
                    Top = sh.Bounds.Bottom,
                    Type = rectType,
                    Name = shapeName,
                    ParentId = sectionId,
                    Retrieval = retrievalKind,
                    Props = new ElementProps(),
                    PageNumber = pageNumber
                };

                RoundToInt(item);
                pageItems.Add(item);
            }
            string result = $"Found {shapes.Count} new shapes.";
            return result;
        }

        public string ConsolidateLines()
        {
            List<Element> pageItems = template.ForPage(pageNumber);

            List<Element> consolidated = new List<Element>();

            List<Element> horizontals = pageItems
                .Where(r => r.Type == ElementType.HorizontalLine)
                .OrderByDescending(r => r.Top)
                .ThenBy(r => r.Left)
                .ToList();

            List<Element> verticals = pageItems
                .Where(r => r.Type == ElementType.VerticalLine)
                .OrderBy(r => r.Left)
                .ThenByDescending(r => r.Top)
                .ToList();

            consolidated.AddRange(MergeAligned(horizontals, isHorizontal: true, pageNumber));
            consolidated.AddRange(MergeAligned(verticals, isHorizontal: false, pageNumber));

            // create or reuse the system section
            Element sysMerged = SystemSectionManager.GetOrCreate(template, pageNumber, RetrievalKind.ConsolidatedLines, template.GetPage(pageNumber).Size);

            foreach (Element item in consolidated)
            {
                item.ParentId = sysMerged.Id;
                item.Retrieval = RetrievalKind.ConsolidatedLines;
                pageItems.Add(item);
            }

            pageItems.RemoveAll(i =>
                i.Retrieval == RetrievalKind.LineH ||
                i.Retrieval == RetrievalKind.LineV);

            List<Element> systemSections = pageItems
                .Where(r => r.Type == ElementType.Section && r.IsSystemContainer)
                .ToList();

            foreach(Element? section in systemSections)
            {
                if (pageItems.Count(r => r.ParentId == section.Id) == 0)
                {
                    pageItems.Remove(section);
                }
            }
            string result = $"Found {consolidated.Count} new lines.";
            return result;
        }

        public string FindRectangles()
        {
            List<Element> pageItems = template.ForPage(pageNumber);

            // 1. Create the 'Used'-trackable lists
            List<NormalizedHLine> hLines = new List<NormalizedHLine>();
            List<NormalizedVLine> vLines = new List<NormalizedVLine>();

            // Get all consolidated lines to be used for detection
            List<Element> linesToSearch = pageItems
                .Where(r => r.Retrieval == RetrievalKind.ConsolidatedLines)
                .ToList();

            foreach (Element? line in linesToSearch)
            {
                if (line.Type == ElementType.HorizontalLine)
                {
                    hLines.Add(new NormalizedHLine(
                        line.Id,
                        line.Top,
                        line.Bottom,
                        line.Left - 1.0f, // Your 'trashold'
                        line.Right + 1.0f
                    ));
                }
                else if (line.Type == ElementType.VerticalLine)
                {
                    vLines.Add(new NormalizedVLine(
                        line.Id,
                        line.Left,
                        line.Right,
                        line.Bottom - 1.0f,
                        line.Top + 1.0f
                    ));
                }
            }

            // 2. Find rectangles
            List<Element> foundRects = FindRectangles(vLines, hLines);

            // 3. Get the IDs of all lines that were used
            HashSet<string> usedLineIds = new HashSet<string>();
            foreach (NormalizedHLine? h in hLines.Where(l => l.Used))
                usedLineIds.Add(h.OriginalId);
            foreach (NormalizedVLine? v in vLines.Where(l => l.Used))
                usedLineIds.Add(v.OriginalId);

            // 4. Remove the used lines from the template
            pageItems.RemoveAll(r => usedLineIds.Contains(r.Id));

            // 5. Add the new "ClosedArea" rectangles
            Element sysAreas = SystemSectionManager.GetOrCreate(template, pageNumber, RetrievalKind.ClosedArea, template.GetPage(pageNumber).Size);

            foreach (Element rect in foundRects)
            {
                rect.PageNumber = pageNumber;
                rect.ParentId = sysAreas.Id;
                rect.Retrieval = RetrievalKind.ClosedArea;
                pageItems.Add(rect);
            }
            string result = $"Found {hLines.Count} horizontal lines and {vLines.Count} vertical lines for rectangle detection.";
            return result;

        }

        private IEnumerable<Element> MergeAligned(List<Element> lines, bool isHorizontal, int pageNumber)
        {
            List<Element> merged = new List<Element>();
            if (lines.Count == 0)
                return merged;

            Element current = CloneLine(lines[0]);

            for (int i = 1; i < lines.Count; i++)
            {
                Element next = lines[i];

                if (CanMerge(current, next, isHorizontal))
                {
                    current = MergeTwo(current, next, isHorizontal);
                }
                else
                {
                    current.Name = current.Type.ToString() + (merged.Count + 1).ToString("000");
                    if (current.Width > minLineLength || current.Height > minLineLength)
                        merged.Add(current);
                    current = CloneLine(next);
                }
            }
            current.Name = current.Type.ToString() + (merged.Count + 1).ToString("000");
            merged.Add(current);
            return merged;
        }

        private bool CanMerge(Element a, Element b, bool isHorizontal)
        {
            if (isHorizontal)
            {
                bool sameY = Math.Abs(a.Top - b.Top) <= CollinearityTolerance;
                //bool touching = b.Left - a.Right <= JoinTolerance && b.Left >= a.Left;
                float t1 = b.Left - a.Right;
                // bool touching = Math.Abs(b.Left - a.Right) <= JoinTolerance;
                bool touching = t1 <= JoinTolerance;
                return sameY && touching;
            }
            else
            {
                bool sameX = Math.Abs(a.Left - b.Left) <= CollinearityTolerance;
                //bool touching = a.Bottom - b.Top <= JoinTolerance && b.Top <= a.Bottom;
                float t1 = a.Bottom - b.Top;
                bool touching = t1 <= JoinTolerance;
                return sameX && touching;
            }
        }

        private Element MergeTwo(Element a, Element b, bool isHorizontal)
        {
            Element merged = CloneLine(a);
            if (isHorizontal)
            {
                merged.Right = Math.Max(a.Right, b.Right);
                merged.Left = Math.Min(a.Left, b.Left);
            }
            else
            {
                //merged.Top = Math.Min(a.Top, b.Top);
                //merged.Bottom = Math.Max(a.Bottom, b.Bottom);
                merged.Top = Math.Max(a.Top, b.Top);
                merged.Bottom = Math.Min(a.Bottom, b.Bottom);
            }
            //merged.Name = $"{a.Name}+{b.Name}";
            return merged;
        }

        private Element CloneLine(Element src)
        {
            return new Element
            {
                PageNumber = src.PageNumber,
                Type = src.Type,
                Left = src.Left,
                Right = src.Right,
                Top = src.Top,
                Bottom = src.Bottom,
                Name = src.Name,
                Retrieval = src.Retrieval,
                Props = new ElementProps()
            };
        }

        private List<Element> FindRectangles(List<NormalizedVLine> vLines, List<NormalizedHLine> hLines)
        {
            List<Element> foundRectangles = new List<Element>();

            IOrderedEnumerable<NormalizedHLine> topLinesByY = hLines.OrderByDescending(h => h.Top).ThenBy(h => h.Left);

            foreach (NormalizedHLine? topLine in topLinesByY)
            {
                IOrderedEnumerable<NormalizedHLine> bottomLinesByY = hLines
                    .Where(b => b.Top < topLine.Top && b.Left <= topLine.Right && b.Right >= topLine.Left)
                    .OrderByDescending(b => b.Top).ThenBy(b => b.Left);
                foreach (NormalizedHLine? bottomLine in bottomLinesByY)
                {
                    bool rectFoundInThisStrip = false;

                    double left = Math.Max(topLine.Left, bottomLine.Left);
                    double right = Math.Min(topLine.Right, bottomLine.Right);

                    IOrderedEnumerable<NormalizedVLine> spanningVLines = vLines
                        .Where(v => v.Bottom <= bottomLine.Top && v.Top >= topLine.Bottom &&
                                    v.Right >= left && v.Left <= right)
                        .OrderBy(v => v.Left);
                    foreach (NormalizedVLine? vLeft in spanningVLines)
                    {
                        NormalizedVLine? vRight = spanningVLines.Where(v => v.Left > vLeft.Left).FirstOrDefault();
                        if (vRight != null)
                        {

                            if (vRight.Right - vLeft.Left >= minRectangleWidth && topLine.Top - bottomLine.Bottom >= minRectangleHeight)
                            {
                                rectFoundInThisStrip = true;
                                topLine.Used = true;
                                vLeft.Used = true;
                                vRight.Used = true;
                                bottomLine.Used = true;
                                foundRectangles.Add(new Element
                                {
                                    Name = $"Rect_{foundRectangles.Count + 1}",
                                    Type = ElementType.ClosedArea,
                                    Left = (float)vLeft.Left,
                                    Right = (float)vRight.Right,
                                    Top = (float)topLine.Top,
                                    Bottom = (float)bottomLine.Bottom,
                                    Props = new ElementProps()
                                });
                            }
                        }
                    }
                    if (rectFoundInThisStrip)
                    {
                        break; // Your optimization
                    }
                }
            }
            return foundRectangles;
        }

        private static void RoundToInt(Element r)
        {
            r.Left = (float)Math.Round(r.Left,1);
            r.Right = (float)Math.Round(r.Right,1);
            r.Top = (float)Math.Round(r.Top,1);
            r.Bottom = (float)Math.Round(r.Bottom,1);
        }

        private static string MakeShortName(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "Value";
            string t = text.Trim().Replace("\r", " ").Replace("\n", " ");
            return t.Length <= 24 ? t : string.Concat(t.AsSpan(0, 24), "…");
        }
    }
}
