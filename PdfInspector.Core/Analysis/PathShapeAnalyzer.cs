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
        public static List<CapturedShape> Analyze(List<CapturedShape> rawShapes, ExtractionOptions options)
        {
            List<CapturedShape> value = [];
            List<CapturedShape> result = value;
            //ShapeKind kind = ShapeKind.Rectangle;

            // 1. Optimization: Remove Duplicates
            if (options.RemoveDuplicatePaths)
            {
                rawShapes = [.. rawShapes.GroupBy(s => new { s.Rect.Left, s.Rect.Top, s.Rect.Width, s.Rect.Height, s.Kind }).Select(g => g.First())];
            }

            foreach (CapturedShape raw in rawShapes)
            {
                // 2. Optimization: Convert Thin Rectangles to Lines
  /*
                if (options.TreatThinRectanglesAsLines)
                {
                    if (raw.Rect.Width < options.MinimumRectangleWidth)
                        kind = ShapeKind.LineV;
                    else if (raw.Rect.Height < options.MinimumRectangleHeight)
                        kind = ShapeKind.LineH;
                    else 
                        kind = ShapeKind.Rectangle;
                }
*/                    
                // 3. Create the Analysis Model
                CapturedShape shape = new(raw.Kind, raw.Segments, raw.Rect, raw.Style);

                result.Add(shape);
            }

/*
            // 4. Optimization: Remove Duplicates
            if (options.RemoveDuplicatePaths)
            {
                // Group by geometry and pick the first one
                result = result
                    .GroupBy(s => new { s.Rect.Left, s.Rect.Top, s.Rect.Width, s.Rect.Height, s.Kind })
                    .Select(g => g.First())
                    .ToList();
            }
*/
            return result;
        }

        // TODO: Add 'ConsolidateLines' here later for the "Merge Collinear" logic
    }
}