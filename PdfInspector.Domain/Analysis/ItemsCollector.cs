using PdfInspector.Domain.Model;

namespace PdfInspector.Domain.Analysis
{
    public class ItemsCollector(PdfTemplate template, int pageNumber)
    {
        public float JoinTolerance = 1.0f;
        public float CollinearityTolerance = 0.9f; // Y or X diff allowed
        public float minRectangleWidth = 5.0f;
        public float minRectangleHeight = 5.0f;
        public float minLineLength = 5.0f;

        public PdfTemplate template = template;
        public int PageNumber { get; set; } = pageNumber;

        public string GetShapes(List<CapturedShape> shapes, int pageNumber)
        {
            this.PageNumber = pageNumber;
            return GetShapes(shapes);
        }

        public int ConsolidateLines(int pageNumber)
        {
            this.PageNumber = pageNumber;
            return ConsolidateLines();
        }

        public int FindRectangles(int pageNumber)
        {
            this.PageNumber = pageNumber;
            return FindRectangles();
        }

        public string GetTexts(List<TextSpan> spans)
        {
            // CHANGE: Get Global System Section for Text
            Element sysText = SystemSectionManager.GetOrCreate(template, RetrievalKind.TextBounds);

            int addedCount = 0;
            foreach (TextSpan t in spans)
            {
                if (t.Rect.Width < 2 || t.Rect.Height < 2) continue;

                Element r = new()
                {
                    Left = t.Rect.Left,
                    Right = t.Rect.Right,
                    Top = t.Rect.Top,
                    Bottom = t.Rect.Bottom,
                    Name = MakeShortName(t.Text),
                    Type = ElementType.Text,
                    ParentId = sysText.Id,
                    Props = new ElementProps(),
                    PageNumber = PageNumber // CRITICAL: Store which page this text belongs to
                };

                RoundToInt(r);

                // CHANGE: Add to Global Section
                sysText.Children.Add(r);
                addedCount++;
            }
            return $"Found {addedCount} new texts.";
        }

        public string GetShapes(List<CapturedShape> shapes)
        {
            // CHANGE: Get Global System Sections for Shapes
            Element sysH = SystemSectionManager.GetOrCreate(template, RetrievalKind.LineH);
            Element sysV = SystemSectionManager.GetOrCreate(template, RetrievalKind.LineV);
            Element sysR = SystemSectionManager.GetOrCreate(template, RetrievalKind.Rectangle);

            // Counters for naming (approximate based on current global count)
            int LineHcount = sysH.Children.Count + 1;
            int LineVcount = sysV.Children.Count + 1;
            int RectCount = sysR.Children.Count + 1;

            int addedCount = 0;
            foreach (CapturedShape sh in shapes)
            {
                Element? targetSection = null;
                string shapeName = "";
                RetrievalKind retrievalKind = RetrievalKind.None;
                ElementType elementType = ElementType.Rectangle;

                switch (sh.Kind)
                {
                    case ShapeKind.LineH:
                        targetSection = sysH;
                        shapeName = "HLine" + LineHcount++.ToString("000");
                        retrievalKind = RetrievalKind.LineH;
                        elementType = ElementType.HorizontalLine;
                        break;
                    case ShapeKind.LineV:
                        targetSection = sysV;
                        shapeName = "VLine" + LineVcount++.ToString("000");
                        retrievalKind = RetrievalKind.LineV;
                        elementType = ElementType.VerticalLine;
                        break;
                    case ShapeKind.Rectangle:
                        targetSection = sysR;
                        shapeName = "Rectangle" + RectCount++.ToString("000");
                        retrievalKind = RetrievalKind.Rectangle;
                        elementType = ElementType.Rectangle;
                        break;
                    default:
                        continue;
                }

                Element item = new()
                {
                    Left = sh.Rect.Left,
                    Right = sh.Rect.Right,
                    Bottom = sh.Rect.Top,
                    Top = sh.Rect.Bottom,
                    Type = elementType,
                    Name = shapeName,
                    ParentId = targetSection.Id,
                    Retrieval = retrievalKind,
                    Props = new ElementProps(),
                    PageNumber = PageNumber // CRITICAL
                };

                RoundToInt(item);

                // CHANGE: Add to Global Section
                targetSection.Children.Add(item);
                addedCount++;
            }
            return $"Found {addedCount} new shapes.";
        }

        public int ConsolidateLines()
        {
            // 1. Get ALL raw lines from the global sections, but FILTER by the current PageNumber
            Element sysH = SystemSectionManager.GetOrCreate(template, RetrievalKind.LineH);
            Element sysV = SystemSectionManager.GetOrCreate(template, RetrievalKind.LineV);

            // We only merge lines that are on THIS page
            var horizontals = sysH.Children
                .Where(x => x.PageNumber == PageNumber)
                .OrderByDescending(r => r.Top).ThenBy(r => r.Left)
                .ToList();

            var verticals = sysV.Children
                .Where(x => x.PageNumber == PageNumber)
                .OrderBy(r => r.Left).ThenByDescending(r => r.Top)
                .ToList();

            List<Element> consolidated = [];
            consolidated.AddRange(MergeAligned(horizontals, isHorizontal: true));
            consolidated.AddRange(MergeAligned(verticals, isHorizontal: false));

            // 2. Get/Create the Global Consolidated Section
            Element sysMerged = SystemSectionManager.GetOrCreate(template, RetrievalKind.ConsolidatedLines);

            foreach (Element item in consolidated)
            {
                item.ParentId = sysMerged.Id;
                item.Retrieval = RetrievalKind.ConsolidatedLines;
                item.PageNumber = PageNumber; // Ensure merged lines know their page

                // Add to Global Section
                sysMerged.Children.Add(item);
            }

            // Optional: You might want to remove the raw lines (horizontals/verticals) from sysH/sysV
            // to avoid duplicates, or keep them as "Raw" data.
            // For now, I will leave them, but often we hide the raw lines once consolidated.

            return consolidated.Count;
        }

        public int FindRectangles()
        {
            // 1. Get consolidated lines for THIS page
            Element sysMerged = SystemSectionManager.GetOrCreate(template, RetrievalKind.ConsolidatedLines);

            var linesToSearch = sysMerged.Children
                .Where(x => x.PageNumber == PageNumber)
                .ToList();

            List<NormalizedHLine> hLines = [];
            List<NormalizedVLine> vLines = [];

            foreach (Element line in linesToSearch)
            {
                if (line.Type == ElementType.HorizontalLine)
                {
                    hLines.Add(new NormalizedHLine(line.Id, line.Top, line.Bottom, line.Left - 1.0f, line.Right + 1.0f));
                }
                else if (line.Type == ElementType.VerticalLine)
                {
                    vLines.Add(new NormalizedVLine(line.Id, line.Left, line.Right, line.Bottom - 1.0f, line.Top + 1.0f));
                }
            }

            // 2. Find rectangles
            List<Element> foundRects = FindRectangles(vLines, hLines);

            // 3. Add to Global Closed Areas
            Element sysAreas = SystemSectionManager.GetOrCreate(template, RetrievalKind.ClosedArea);

            foreach (Element rect in foundRects)
            {
                rect.PageNumber = PageNumber;
                rect.ParentId = sysAreas.Id;
                rect.Retrieval = RetrievalKind.ClosedArea;
                sysAreas.Children.Add(rect);
            }

            // Note: We are NOT removing the lines used to form the rectangle from the global list here.
            // You can implement that logic if you want to "consume" the lines.

            return foundRects.Count;
        }

        //        private List<Element> MergeAligned(List<Element> lines, bool isHorizontal, int pageNumber)
        private List<Element> MergeAligned(List<Element> lines, bool isHorizontal)
        {
            List<Element> merged = [];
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

        private static Element MergeTwo(Element a, Element b, bool isHorizontal)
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

        private static Element CloneLine(Element src)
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
            List<Element> foundRectangles = [];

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
