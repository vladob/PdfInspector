
using PdfInspector.Domain.Model;
using System.Numerics;

namespace PdfInspector.Domain.Analysis
{
    public class NormalizedVLine(string id, double left, double right, double bottom, double top)
    {
        public string OriginalId { get; } = id;         //public double X { get; }
        public double Left { get; } = left; public double Right { get; } = right; public double Bottom { get; } = bottom; public double Top { get; } = top;
        public bool Used { get; set; } = false;
    }

    public class NormalizedHLine(string id, double top, double bottom, double left, double right)
    {
        public string OriginalId { get; } = id;         //public double Y { get; }
        public double Top { get; } = top; public double Bottom { get; } = bottom; public double Left { get; } = left; public double Right { get; } = right;
        public bool Used { get; set; } = false;
    }

    public class RectangleFinder
    {
        public float trashold = 1.0f; // Assumed from your code
        public float minWidth = 5.0f;
        public float minHeight = 5.0f;
        public int pageNumber = 0;
        public TemplateModel template;

        public RectangleFinder(TemplateModel template, int pageNumber)
        {
            this.template = template;
            this.pageNumber = pageNumber;
        }
        public RectangleFinder(TemplateModel template, int pageNumber, float trashold, float minWidth, float minHeight)
        {
            this.template = template;
            this.trashold = trashold;
            this.minWidth = minWidth;
            this.minHeight = minHeight;
            this.pageNumber = pageNumber;
        }

        public string Start()
        {
            var pageItems = template.ForPage(pageNumber);

            // 1. Create the 'Used'-trackable lists
            var hLines = new List<NormalizedHLine>();
            var vLines = new List<NormalizedVLine>();

            // Get all consolidated lines to be used for detection
            var linesToSearch = pageItems
                .Where(r => r.Retrieval == RetrievalKind.ConsolidatedLines)
                .ToList();

            foreach (var line in linesToSearch)
            {
                if (line.Type == RectType.HorizontalLine)
                {
                    hLines.Add(new NormalizedHLine(
                        line.Id,
                        line.Top,
                        line.Bottom,
                        line.Left - 1.0f, // Your 'trashold'
                        line.Right + 1.0f
                    ));
                }
                else if (line.Type == RectType.VerticalLine)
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
            var foundRects = FindRectangles(vLines, hLines);

            // 3. Get the IDs of all lines that were used
            var usedLineIds = new HashSet<string>();
            foreach (var h in hLines.Where(l => l.Used))
                usedLineIds.Add(h.OriginalId);
            foreach (var v in vLines.Where(l => l.Used))
                usedLineIds.Add(v.OriginalId);

            // 4. Remove the used lines from the template
            pageItems.RemoveAll(r => usedLineIds.Contains(r.Id));

            // 5. Add the new "ClosedArea" rectangles
            var sysAreas = SystemSectionManager.GetOrCreate(template, pageNumber, RetrievalKind.ClosedArea, template.GetPage(pageNumber).Size);
            SystemSectionManager.Clear(template, pageNumber, RetrievalKind.ClosedArea);

            foreach (var rect in foundRects)
            {
                rect.PageNumber = pageNumber;
                rect.ParentId = sysAreas.Id;
                rect.Retrieval = RetrievalKind.ClosedArea;
                pageItems.Add(rect);
            }
            string result = $"Found {hLines.Count} horizontal lines and {vLines.Count} vertical lines for rectangle detection.";
            return result;

        }

        /// <summary>
        /// Main method. Note the new signature.
        /// </summary>

        public List<RectEntity> FindRectangles(List<NormalizedVLine> vLines, List<NormalizedHLine> hLines)
        {
            var foundRectangles = new List<RectEntity>();

            var topLinesByY = hLines.OrderByDescending(h => h.Top).ThenBy(h => h.Left);

            foreach (var topLine in topLinesByY)
            {
                var bottomLinesByY = hLines
                    .Where(b => b.Top < topLine.Top && b.Left <= topLine.Right && b.Right >= topLine.Left)
                    .OrderByDescending(b => b.Top).ThenBy(b => b.Left);
                foreach (var bottomLine in bottomLinesByY)
                {
                    bool rectFoundInThisStrip = false;

                    var left = Math.Max(topLine.Left, bottomLine.Left);
                    var right = Math.Min(topLine.Right, bottomLine.Right);

                    var spanningVLines = vLines
                        .Where(v => v.Bottom <= bottomLine.Top && v.Top >= topLine.Bottom &&
                                    v.Right >= left && v.Left <= right)
                        .OrderBy(v => v.Left);
                    foreach(var vLeft in spanningVLines)
                    {
                        var vRight = spanningVLines.Where(v => v.Left > vLeft.Left).FirstOrDefault();
                        if (vRight != null)
                        {

                            if (vRight.Right - vLeft.Left >= minWidth && topLine.Top - bottomLine.Bottom >= minHeight)
                            {
                                rectFoundInThisStrip = true;
                                topLine.Used = true;
                                vLeft.Used = true;
                                vRight.Used = true;
                                bottomLine.Used = true;
                                foundRectangles.Add(new RectEntity
                                {
                                    Name = $"Rect_{foundRectangles.Count + 1}",
                                    Type = RectType.ClosedArea,
                                    Left = (float)vLeft.Left,
                                    Right = (float)vRight.Right,
                                    Top = (float)topLine.Top,
                                    Bottom = (float)bottomLine.Bottom,
                                    Props = new RectProps()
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
    }

}