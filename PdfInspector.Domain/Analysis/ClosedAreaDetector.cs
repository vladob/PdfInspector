using PdfInspector.WinForms;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PdfInspector.Domain
{
    public static class ClosedAreaDetector
    {
        private const float Tolerance = 2.0f; // coordinate match tolerance

        public static List<RectEntity> FindClosedAreas(IEnumerable<RectEntity> lines, int pageNumber)
        {
            var areas = new List<RectEntity>();

            var horizontals = lines
                .Where(r => r.Type == RectType.HorizontalLine)
                .OrderBy(r => r.Top)
                .ToList();

            var verticals = lines
                .Where(r => r.Type == RectType.VerticalLine)
                .OrderBy(r => r.Left)
                .ToList();

            for (int iTop = 0; iTop < horizontals.Count; iTop++)
            {
                var top = horizontals[iTop];
                for (int iBottom = iTop + 1; iBottom < horizontals.Count; iBottom++)
                {
                    var bottom = horizontals[iBottom];

                    // same X-range overlap
                    if (!XRangesOverlap(top, bottom)) continue;

                    for (int iLeft = 0; iLeft < verticals.Count; iLeft++)
                    {
                        var left = verticals[iLeft];
                        if (!YRangesOverlap(left, top, bottom)) continue;

                        for (int iRight = iLeft + 1; iRight < verticals.Count; iRight++)
                        {
                            var right = verticals[iRight];
                            if (!YRangesOverlap(right, top, bottom)) continue;

                            // now verify that rectangle closes
                            if (FormsClosedRectangle(top, bottom, left, right))
                            {
                                var rect = new RectEntity
                                {
                                    PageNumber = pageNumber,
                                    Type = RectType.ClosedArea,
                                    Left = left.Left,
                                    Right = right.Left,
                                    Top = top.Top,
                                    Bottom = bottom.Top,
                                    Retrieval = RetrievalKind.ClosedArea,
                                    Name = $"Closed_{areas.Count + 1}",
                                    Props = new RectProps()
                                };
                                areas.Add(rect);
                            }
                        }
                    }
                }
            }

            return areas;
        }

        private static bool XRangesOverlap(RectEntity top, RectEntity bottom)
        {
            return (Math.Min(top.Right, bottom.Right) - Math.Max(top.Left, bottom.Left)) > Tolerance;
        }

        private static bool YRangesOverlap(RectEntity vertical, RectEntity top, RectEntity bottom)
        {
            return (vertical.Top >= bottom.Top - Tolerance && vertical.Bottom <= top.Top + Tolerance);
        }

        private static bool FormsClosedRectangle(RectEntity top, RectEntity bottom, RectEntity left, RectEntity right)
        {
            bool topBottomAligned = Math.Abs(top.Top - bottom.Top) > Tolerance;
            bool leftRightAligned = Math.Abs(right.Left - left.Left) > Tolerance;
            bool widthPositive = right.Left > left.Left + Tolerance;
            bool heightPositive = top.Top > bottom.Top + Tolerance;
            return topBottomAligned && leftRightAligned && widthPositive && heightPositive;
        }
    }
}
