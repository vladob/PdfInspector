using PdfInspector.Domain.Model;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PdfInspector.Core.Analysis
{
    public static class PathShapeAnalyzer
    {
        /// <summary>
        /// Analyzes raw captured shapes, classifies them, and applies optimizations.
        /// </summary>
        public static List<CapturedShape> Analyze(
            List<CapturedShape> rawShapes,
            bool treatThinRectanglesAsLines,
            bool removeDuplicates)
        {
            var result = new List<CapturedShape>();

            foreach (var raw in rawShapes)
            {
                // 1. Identify the Shape Kind
                ShapeKind kind = DetermineShapeKind(raw);

                // 2. Create the Analysis Model
                CapturedShape shape = new CapturedShape(kind, raw.Segments, raw.Rect, raw.Style);

                // 3. Optimization: Convert Thin Rectangles to Lines
                /*
                if (treatThinRectanglesAsLines && shape.Kind == ShapeKind.Rectangle)
                {
                    if (IsThinLine(shape.Rect))
                    {
                        shape.Kind = ShapeKind.Line;
                    }
                }
                */
                result.Add(shape);
            }

            // 4. Optimization: Remove Duplicates
            if (removeDuplicates)
            {
                // Group by geometry and pick the first one
                result = result
                    .GroupBy(s => new { s.Rect.Left, s.Rect.Top, s.Rect.Width, s.Rect.Height, s.Kind })
                    .Select(g => g.First())
                    .ToList();
            }

            return result;
        }

        private static ShapeKind DetermineShapeKind(CapturedShape raw)
        {
            // Heuristic: If it has width AND height, it's likely a rectangle/box.
            // If one dimension is effectively zero, it's a line.

            // Note: Since we calculate bounds 'on the fly' in the listener,
            // we can rely on the Bounding Box for a quick check.

            const float LineThicknessThreshold = 0.5f; // Tolerance for "visual" lines

            bool hasWidth = raw.Rect.Width > LineThicknessThreshold;
            bool hasHeight = raw.Rect.Height > LineThicknessThreshold;

            if (raw.Rect.Width < LineThicknessThreshold)
            {
                return ShapeKind.LineV;
            }
            else if (raw.Rect.Height < LineThicknessThreshold)
            {
                return ShapeKind.LineH;
            }
            else
            {
                return ShapeKind.Rectangle;
            }

        }

        private static bool IsThinLine(PdfRect rect)
        {
            // A "Thin Rectangle" is a visual line drawn as a box (e.g. height 1.5px)
            const float MaxThicknessForLine = 2.5f;

            // Vertical Line (Tall but narrow)
            if (rect.Height > rect.Width && rect.Width <= MaxThicknessForLine)
                return true;

            // Horizontal Line (Wide but short)
            if (rect.Width > rect.Height && rect.Height <= MaxThicknessForLine)
                return true;

            return false;
        }

        // TODO: Add 'ConsolidateLines' here later for the "Merge Collinear" logic
    }
}