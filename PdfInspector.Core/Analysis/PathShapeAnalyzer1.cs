using iText.Kernel.XMP.Options;
using PdfInspector.Domain.Model;
using System.Drawing;

namespace PdfInspector.Core.Analysis
{
    public static class PathShapeAnalyzer1
    {
        public static List<CapturedShape> Analyze(List<CapturedShape> rawShapes, ExtractionOptions options)
        {
            // Working list
            List<CapturedShape> shapes = [.. rawShapes];

            // 1. Convert Thin Rectangles to Lines
            if (options.TreatThinRectanglesAsLines)
            {
                shapes = ConvertThinRectangles(shapes, options);
            }

            // 2. Remove Duplicates (Integer rounding)
            if (options.RemoveDuplicatePaths)
            {
                shapes = DeduplicateShapes(shapes);
            }

            // 3. Merge Collinear Lines
            if (options.MergeCollinearLines)
            {
                shapes = MergeCollinearLines(shapes, options.CollinearityTolerance);
            }

            // 4. Find Closed Areas (Reconstruct rectangles from lines)
            if (options.FindClosedAreas)
            {
                //List<CapturedShape> closedAreas = FindClosedAreasFromLines(shapes);

                List<CapturedShape> closedAreas = FindClosedAreas(shapes, options);
                shapes.AddRange(closedAreas);
            }

            return shapes;
        }

        private static List<CapturedShape> ConvertThinRectangles(List<CapturedShape> input, ExtractionOptions options)
        {
            List<CapturedShape> result = [];

            foreach (CapturedShape shape in input)
            {
                // Only process rectangles or polylines that look like rectangles
                if (shape.Kind == ShapeKind.Rectangle || shape.Kind == ShapeKind.Polyline)
                {
                    if (shape.Rect.Width <= options.MinimumRectangleWidth)
                    {
                        // Convert to Vertical Line
                        CapturedShape newShape = shape with { Kind = ShapeKind.LineV };
                        result.Add(newShape);
                        continue;
                    }
                    if (shape.Rect.Height <= options.MinimumRectangleHeight)
                    {
                        // Convert to Horizontal Line
                        CapturedShape newShape = shape with { Kind = ShapeKind.LineH };
                        result.Add(newShape);
                        continue;
                    }
                }
                result.Add(shape);
            }
            return result;
        }

        private static List<CapturedShape> DeduplicateShapes(List<CapturedShape> input)
        {
            // Group by coordinates rounded to integer to find visual duplicates
            return [.. input
                .GroupBy(s => new
                {
                    L = (int)Math.Round(s.Rect.Left),
                    T = (int)Math.Round(s.Rect.Top),
                    R = (int)Math.Round(s.Rect.Right),
                    B = (int)Math.Round(s.Rect.Bottom),
                    s.Kind
                }).Select(g => g.First())];
        }

        private static List<CapturedShape> MergeCollinearLines(List<CapturedShape> input, float tolerance)
        {
            List<CapturedShape> horizontal = [.. input.Where(s => s.Kind == ShapeKind.LineH)];
            List<CapturedShape> vertical = [.. input.Where(s => s.Kind == ShapeKind.LineV)];
            List<CapturedShape> others = [.. input.Where(s => s.Kind != ShapeKind.LineH && s.Kind != ShapeKind.LineV)];

            List<CapturedShape> mergedH = MergeLines(horizontal, isVertical: false, tolerance);
            List<CapturedShape> mergedV = MergeLines(vertical, isVertical: true, tolerance);

            List<CapturedShape> result = [.. mergedH, .. mergedV, .. others];

            return result;
        }

        private static List<CapturedShape> MergeLines(List<CapturedShape> lines, bool isVertical, float tolerance)
        {
            if (lines.Count == 0) return lines;

            // Sort logic:
            // If Vertical: Group by X (Left), then Sort by Bottom (Y)
            // If Horizontal: Group by Y (Top), then Sort by Left (X)

            IEnumerable<IGrouping<int, CapturedShape>> groups = isVertical
                ? lines.GroupBy(l => (int)l.Rect.Left) // Group by X
                : lines.GroupBy(l => (int)l.Rect.Top); // Group by Y

            List<CapturedShape> result = [];

            foreach (IGrouping<int, CapturedShape> group in groups)
            {
                // Sort the line segments in the group along their primary axis
                List<CapturedShape> sorted = isVertical
                    ? [.. group.OrderBy(l => l.Rect.Bottom)]
                    : [.. group.OrderBy(l => l.Rect.Left)];

                CapturedShape? current = sorted[0];

                for (int i = 1; i < sorted.Count; i++)
                {
                    CapturedShape next = sorted[i];
                    bool overlaps = false;

                    if (isVertical)
                    {
                        // Check if Next.Bottom is within tolerance of Current.Top
                        // (Assuming Y grows upwards, Top > Bottom. If Y grows down, swap logic. 
                        // PDF usually Y grows Up, iText coordinates imply Bottom < Top)
                        if (next.Rect.Bottom <= current.Rect.Top + tolerance)
                        {
                            overlaps = true;
                            // Merge: Extend current.Top to max of both
                            float newTop = Math.Max(current.Rect.Top, next.Rect.Top);
                            float newBottom = Math.Min(current.Rect.Bottom, next.Rect.Bottom); // Should be current, but safe to check

                            // Create merged rect
                            PdfRect newRect = new(current.Rect.Left, newTop, current.Rect.Right, newBottom);
                            current = current with { Rect = newRect };
                        }
                    }
                    else // Horizontal
                    {
                        // Check if Next.Left is within tolerance of Current.Right
                        if (next.Rect.Left <= current.Rect.Right + tolerance)
                        {
                            overlaps = true;
                            // Merge: Extend current.Right
                            float newRight = Math.Max(current.Rect.Right, next.Rect.Right);
                            float newLeft = Math.Min(current.Rect.Left, next.Rect.Left);

                            PdfRect newRect = new(newLeft, current.Rect.Top, newRight, current.Rect.Bottom);
                            current = current with { Rect = newRect };
                        }
                    }

                    if (!overlaps)
                    {
                        result.Add(current);
                        current = next;
                    }
                }
                if (current != null) result.Add(current);
            }

            return result;
        }

        /// <summary>
        /// Attempts to find rectangular areas formed by intersections of Horizontal and Vertical lines.
        /// </summary>
        private static List<CapturedShape> FindClosedAreasFromLines(List<CapturedShape> shapes)
        {
            List<CapturedShape> areas = [];

            List<CapturedShape> hLines = [.. shapes.Where(s => s.Kind == ShapeKind.LineH).OrderBy(s => s.Rect.Top)];
            List<CapturedShape> vLines = [.. shapes.Where(s => s.Kind == ShapeKind.LineV).OrderBy(s => s.Rect.Left)];

            // Simple Grid Detection Strategy:
            // Iterate every pair of H lines and every pair of V lines to see if they form a box.
            // Note: This is O(N^4) in worst case. Optimized by spatial checks.

            // Limit checks to prevent performance degradation on complex drawings
            if (hLines.Count > 100 || vLines.Count > 100) return areas;

            for (int i = 0; i < hLines.Count; i++)
            {
                CapturedShape topH = hLines[i];
                for (int j = i + 1; j < hLines.Count; j++)
                {
                    CapturedShape bottomH = hLines[j];

                    // Optimization: Height sanity check (e.g., ignore if lines are too far apart or crossed)
                    if (Math.Abs(topH.Rect.Top - bottomH.Rect.Top) < 2.0f) continue; // Same Y

                    // Determine common X range
                    float startX = Math.Max(topH.Rect.Left, bottomH.Rect.Left);
                    float endX = Math.Min(topH.Rect.Right, bottomH.Rect.Right);

                    if (startX >= endX) continue; // No overlap

                    // Find V lines that close this band
                    List<CapturedShape> closingV = [.. vLines.Where(v =>
                        v.Rect.Left >= startX - 1 &&
                        v.Rect.Left <= endX + 1 &&
                        v.Rect.Top >= topH.Rect.Top - 1 && // V line must touch/cross top H
                        v.Rect.Bottom <= bottomH.Rect.Top + 1 // V line must touch/cross bottom H
                    ).OrderBy(v => v.Rect.Left)];

                    // If we have at least 2 V lines closing the gap
                    for (int k = 0; k < closingV.Count - 1; k++)
                    {
                        CapturedShape leftV = closingV[k];
                        // Find the next V line that forms a logical cell
                        // Usually the immediate next one
                        CapturedShape rightV = closingV[k + 1];

                        // Create the area
                        PdfRect areaRect = new(leftV.Rect.Left, topH.Rect.Top, rightV.Rect.Right, bottomH.Rect.Bottom);

                        // Check if this is a valid positive area
                        if (areaRect.Width > 2 && areaRect.Height > 2)
                        {
                            areas.Add(new CapturedShape(
                                ShapeKind.ClosedArea, // Or a specific "ClosedArea" kind if added to enum
                                [], // No segments needed for reconstruction
                                areaRect,
                                new PathStyle(0, "None", "None") // Virtual shape
                            ));
                        }
                    }
                }
            }

            return areas;
        }

        private static List<CapturedShape> FindClosedAreas(List<CapturedShape> shapes, ExtractionOptions options)
        {
            List<CapturedShape> hLines = [.. shapes.Where(s => s.Kind == ShapeKind.LineH).OrderBy(s => s.Rect.Top)];
            List<CapturedShape> vLines = [.. shapes.Where(s => s.Kind == ShapeKind.LineV).OrderBy(s => s.Rect.Top)];

            // Get all consolidated lines to be used for detection

            List<CapturedShape> foundRectangles = [];

            IOrderedEnumerable<CapturedShape> topLinesByY = hLines.OrderByDescending(h => h.Rect.Top).ThenBy(h => h.Rect.Left);

            foreach (CapturedShape? topLine in topLinesByY)
            {
                IOrderedEnumerable<CapturedShape> bottomLinesByY = hLines
                    .Where(b => b.Rect.Top < topLine.Rect.Top && b.Rect.Left <= topLine.Rect.Right && b.Rect.Right >= topLine.Rect.Left)
                    .OrderByDescending(b => b.Rect.Top).ThenBy(b => b.Rect.Left);
                foreach (CapturedShape? bottomLine in bottomLinesByY)
                {
                    bool rectFoundInThisStrip = false;

                    double left = Math.Max(topLine.Rect.Left, bottomLine.Rect.Left) - 1;
                    double right = Math.Min(topLine.Rect.Right, bottomLine.Rect.Right) + 1;

                    IOrderedEnumerable<CapturedShape> spanningVLines = vLines
                        .Where(v => v.Rect.Bottom - 1 <= bottomLine.Rect.Top && v.Rect.Top +1 >= topLine.Rect.Bottom &&
                                    v.Rect.Right >= left && v.Rect.Left <= right)
                        .OrderBy(v => v.Rect.Left);
                    foreach (CapturedShape? vLeft in spanningVLines)
                    {
                        CapturedShape? vRight = spanningVLines.Where(v => v.Rect.Left > vLeft.Rect.Left).FirstOrDefault();
                        if (vRight != null)
                        {

                            if (vRight.Rect.Right - vLeft.Rect.Left >= options.MinimumRectangleWidth && topLine.Rect.Top - bottomLine.Rect.Bottom >= options.MinimumRectangleHeight)
                            {
                                rectFoundInThisStrip = true;
                                topLine.Used = true;
                                vLeft.Used = true;
                                vRight.Used = true;
                                bottomLine.Used = true;
                                foundRectangles.Add(new CapturedShape(
                                    ShapeKind.ClosedArea,
                                    [],
                                    new PdfRect(
                                        (float)vLeft.Rect.Left,
                                        (float)topLine.Rect.Top,
                                        (float)vRight.Rect.Right,
                                        (float)bottomLine.Rect.Bottom
                                    ),
                                    new PathStyle(0, "None", "None") // Virtual shape
                                ));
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
