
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