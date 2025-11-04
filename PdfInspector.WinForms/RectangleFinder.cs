using iText.Kernel.Geom;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using static System.Collections.Specialized.BitVector32;

namespace PdfInspector.WinForms
{
    internal class RectangleFinder
    {
        public int trashold = 2;

        // A simplified vertical line
        public record NormalizedVLine(double X, double Y1, double Y2); // Y1 < Y2

        // A simplified horizontal line
        public record NormalizedHLine(double Y, double X1, double X2); // X1 < X2

        public List<RectEntity> FindRectanglesOld(List<RectEntity> input)
        {
            var foundRectangles = new List<RectEntity>();

            // --- Step 1: Deserialize and Normalize Lines ---

            //var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            //var input = JsonSerializer.Deserialize<JsonInput>(jsonContent, jsonOptions);

            //if (input?.Lines == null) return foundRectangles;

            var vLines = new List<NormalizedVLine>();
            var hLines = new List<NormalizedHLine>();

            foreach (var line in input)
            {
                if (line.Type == RectType.VerticalLine)
                {
                    // We use 'Left' as the canonical X for a vertical line
                    vLines.Add(new NormalizedVLine(
                        X: Math.Min(line.Left,line.Right),
                        Y1: Math.Min(line.Top, line.Bottom)- trashold,
                        Y2: Math.Max(line.Top, line.Bottom)+ trashold
                    ));
                }
                else if (line.Type == RectType.HorizontalLine)
                {
                    // We use 'Bottom' as the canonical Y for a horizontal line
                    // (assuming Y increases upwards)
                    hLines.Add(new NormalizedHLine(
                        Y: Math.Min(line.Top, line.Bottom),
                        X1: Math.Min(line.Left, line.Right)- trashold,
                        X2: Math.Max(line.Left, line.Right)+ trashold
                    ));
                }
            }

            // --- Step 2: Get all unique Y-coordinates for the sweep-line ---

            // We get all unique Y-coordinates from horizontal lines.
            // These define the "strips" we will sweep.
            var yCoords = new SortedSet<double>(hLines.Select(h => h.Y));

            // Convert to a list, sorted top-to-bottom (descending)
            var yList = yCoords.Reverse().ToList();

            // For faster lookups, group horizontal lines by their Y-coordinate
            var hLinesByY = hLines.ToLookup(h => h.Y);

            // --- Step 3: Sweep the plane from Top to Bottom ---

            for (int i = 0; i < yList.Count - 1; i++)
            {
                double yTop = yList[i];
                double yBottom = yList[i + 1];

                // --- Step 4: Find all V-Lines that span this strip ---

                var spanningVLines = vLines
                    .Where(v => v.Y1 <= yBottom && v.Y2 >= yTop)
                    .OrderBy(v => v.X)
                    .ToList();

                if (spanningVLines.Count < 2) continue; // Need at least two to form a rect

                // --- Step 5: Check adjacent pairs of V-Lines ---

                for (int j = 0; j < spanningVLines.Count - 1; j++)
                {
                    var vLeft = spanningVLines[j];
                    var vRight = spanningVLines[j + 1];

                    double xLeft = vLeft.X;
                    double xRight = vRight.X;

                    // --- Step 6: Verify H-Lines exist at Top and Bottom ---

                    // Check for a top line
                    bool hasTop = hLinesByY[yTop].Any(h => h.X1 <= xLeft && h.X2 >= xRight);

                    // Check for a bottom line
                    bool hasBottom = hLinesByY[yBottom].Any(h => h.X1 <= xLeft && h.X2 >= xRight);

                    if (hasTop && hasBottom)
                    {
                        // We found an elemental rectangle!

                        // ** NOTE: ADJUST HERE if you want different coordinates **
                        // This creates the rect based on the canonical coordinates.
                        // Your example (301, 800, 552, 771) might be calculated as
                        // Left = vLeft.X + 2 (or vLeft.Right + 1), etc.
                        foundRectangles.Add(new RectEntity 
                        { 
                            Name = $"Rect_{foundRectangles.Count + 1}",
                            Type = RectType.ClosedArea,
                            Left = (float)xLeft,
                            Right = (float)xRight,
                            Top = (float)yTop,
                            Bottom = (float)yBottom,
                            Props = new RectProps()
                        }
                            
                         );
                    }
                }
            }

            return foundRectangles;
        }

        public List<RectEntity> FindRectangles(List<RectEntity> input)
        {
            var foundRectangles = new List<RectEntity>();

            // --- Step 1: Normalize Lines (Unchanged) ---
            var vLines = new List<NormalizedVLine>();
            var hLines = new List<NormalizedHLine>();

            foreach (var line in input)
            {
                if (line.Type == RectType.VerticalLine)
                {
                    vLines.Add(new NormalizedVLine(
                        X: Math.Min(line.Left, line.Right),
                        Y1: Math.Min(line.Top, line.Bottom) - trashold,
                        Y2: Math.Max(line.Top, line.Bottom) + trashold
                    ));
                }
                else if (line.Type == RectType.HorizontalLine)
                {
                    hLines.Add(new NormalizedHLine(
                        Y: Math.Min(line.Top, line.Bottom),
                        X1: Math.Min(line.Left, line.Right) - trashold,
                        X2: Math.Max(line.Left, line.Right) + trashold
                    ));
                }
            }

            // --- Step 2: Get all unique Y-coordinates (Unchanged) ---
            var yCoords = new SortedSet<double>(hLines.Select(h => h.Y));
            var yList = yCoords.Reverse().ToList(); // Sorted top-to-bottom
            var hLinesByY = hLines.ToLookup(h => h.Y);

            // --- Step 3: Sweep the plane (With your optimization) ---

            for (int i = 0; i < yList.Count - 1; i++)
            {
                double yTop = yList[i];

                // This loop finds the 'yBottom'
                for (int k = i + 1; k < yList.Count; k++)
                {
                    double yBottom = yList[k];

                    // This flag will track if we found anything in this strip
                    bool rectFoundInThisStrip = false;

                    var spanningVLines = vLines
                        .Where(v => v.Y1 <= yBottom && v.Y2 >= yTop)
                        .OrderBy(v => v.X)
                        .ToList();

                    if (spanningVLines.Count < 2) continue;

                    // This loop checks all vertical pairs (vLeft, vRight)
                    for (int j = 0; j < spanningVLines.Count - 1; j++)
                    {
                        var vLeft = spanningVLines[j];
                        var vRight = spanningVLines[j + 1];

                        double xLeft = vLeft.X;
                        double xRight = vRight.X;

                        bool hasTop = hLinesByY[yTop].Any(h => h.X1 <= xLeft && h.X2 >= xRight);
                        bool hasBottom = hLinesByY[yBottom].Any(h => h.X1 <= xLeft && h.X2 >= xRight);

                        if (hasTop && hasBottom)
                        {
                            // We found an elemental rectangle!
                            foundRectangles.Add(new RectEntity
                            {
                                Name = $"Rect_{foundRectangles.Count + 1}",
                                Type = RectType.ClosedArea,
                                Left = (float)xLeft,
                                Right = (float)xRight,
                                Top = (float)yTop,
                                Bottom = (float)yBottom,
                                Props = new RectProps()
                            });

                            // Set the flag. We know this yBottom is valid.
                            rectFoundInThisStrip = true;
                        }
                    }

                    // **THE OPTIMIZATION**:
                    // If we found any rectangles in this strip,
                    // we break from the 'k' loop. We don't need to
                    // check this yTop against any lower yBottoms.
                    if (rectFoundInThisStrip)
                    {
                        break; // Exit the 'k' loop
                    }
                }
            }

            return foundRectangles;
        }

        // Add this new function to your RectangleFinder.cs class
        public List<RectEntity> MergeRectangles(List<RectEntity> rects)
        {
            // Use a copy so we can modify it
            var mergedRects = new List<RectEntity>(rects);

            // We'll use this as a tolerance,
            // using your 'trashold' seems appropriate.
            double tolerance = (double)trashold;

            bool mergedThisPass = true;
            while (mergedThisPass)
            {
                mergedThisPass = false;

                // We iterate backwards, so we can safely remove items
                for (int i = mergedRects.Count - 1; i > 0; i--)
                {
                    for (int j = i - 1; j >= 0; j--)
                    {
                        var r1 = mergedRects[i];
                        var r2 = mergedRects[j];

                        // Check for horizontal merge
                        // Are they side-by-side and vertically aligned?
                        bool horizontalTouch = Math.Abs(r1.Right - r2.Left) <= tolerance || Math.Abs(r1.Left - r2.Right) <= tolerance;
                        bool verticalAlign = Math.Abs(r1.Top - r2.Top) <= tolerance && Math.Abs(r1.Bottom - r2.Bottom) <= tolerance;

                        if (horizontalTouch && verticalAlign)
                        {
                            // Create new merged rect
                            var merged = new RectEntity
                            {
                                Name = $"Merged_{r1.Name}+{r2.Name}",
                                Type = RectType.ClosedArea,
                                Left = Math.Min(r1.Left, r2.Left),
                                Right = Math.Max(r1.Right, r2.Right),
                                Top = r1.Top, // or r2.Top
                                Bottom = r1.Bottom, // or r2.Bottom
                                Props = new RectProps()
                            };

                            // Replace the two rects with the new merged one
                            mergedRects[j] = merged; // Replace r2
                            mergedRects.RemoveAt(i); // Remove r1

                            mergedThisPass = true;
                            break; // Restart inner loop
                        }

                        // Check for vertical merge
                        // Are they stacked and horizontally aligned?
                        bool verticalTouch = Math.Abs(r1.Top - r2.Bottom) <= tolerance || Math.Abs(r1.Bottom - r2.Top) <= tolerance;
                        bool horizontalAlign = Math.Abs(r1.Left - r2.Left) <= tolerance && Math.Abs(r1.Right - r2.Right) <= tolerance;

                        if (verticalTouch && horizontalAlign)
                        {
                            // Create new merged rect
                            var merged = new RectEntity
                            {
                                Name = $"Merged_{r1.Name}+{r2.Name}",
                                Type = RectType.ClosedArea,
                                Left = r1.Left, // or r2.Left
                                Right = r1.Right, // or r2.Right
                                Top = Math.Max(r1.Top, r2.Top), // Y increases upwards? If so, this is correct.
                                Bottom = Math.Min(r1.Bottom, r2.Bottom), // Otherwise, swap Min/Max
                                Props = new RectProps()
                            };

                            // Replace the two rects with the new merged one
                            mergedRects[j] = merged; // Replace r2
                            mergedRects.RemoveAt(i); // Remove r1

                            mergedThisPass = true;
                            break; // Restart inner loop
                        }
                    }
                }
            }

            return mergedRects;
        }

    }
}
