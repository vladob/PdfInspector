using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using PdfInspector.Core.Model;
using PdfInspector.Core.Parsing;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PdfInspector.Core.Extraction
{
    using RectF = System.Drawing.RectangleF;

    public enum ShapeKind
    {
        LineH,
        LineV,
        Rectangle,
        Polyline
    }

    public record CapturedShape(
        int Page,
        ShapeKind Kind,
        RectF Bounds,
        bool? Visible,
        float LineWidth,
        List<PathSegment> Segments
    );


    public static class PathCaptureProcessor
    {

        private static float F(float? v) => v.GetValueOrDefault();
        private static bool B(bool? v) => v.GetValueOrDefault();



        public static List<CapturedShape> CaptureAll(string pdfPath, int page)
        {
            using var reader = new PdfReader(pdfPath);
            using var doc = new PdfDocument(reader);
            var listener = new PathCaptureListener();
            var proc = new PdfCanvasProcessor(listener);
            var pageSize = doc.GetPage(page).GetPageSize();
            listener.BeginPage(page);
            proc.ProcessPageContent(doc.GetPage(page));

            // Read from PathShape.Style (if it exists)


            var shapes = listener.Shapes
                .SelectMany(s => ClassifySegments(s, page)).ToList();

            var distinct = shapes
                .GroupBy(s => new { s.Kind, X = s.Bounds.X, Y = s.Bounds.Y, W = s.Bounds.Width, H = s.Bounds.Height })
                .Select(g => g.First())
                .ToList();

            bool IsNear(float a, float b, float eps = 2f) => Math.Abs(a - b) <= eps;

            var pageW = (float)pageSize.GetWidth();
            var pageH = (int)pageSize.GetHeight();

            var filtered = distinct.Where(sh =>
            {
                if (sh.Kind != ShapeKind.Rectangle) return true;
                var b = sh.Bounds;
                // reject page/full-margin rectangles
                bool looksLikeFullPage =
                    IsNear(b.X, 0) && IsNear(b.Y, 0) &&
                    IsNear(b.Width, pageW) && IsNear(b.Height, pageH);
                // also drop “almost full page” (optional)
                bool nearlyFullWidth = b.Width > pageW - 10 && b.X < 5 && (b.Y < 5 || b.Y + b.Height > pageH - 5);
                bool nearlyFullHeight = b.Height > pageH - 10 && b.Y < 5 && (b.X < 5 || b.X + b.Width > pageW - 5);
                return !(looksLikeFullPage || nearlyFullWidth || nearlyFullHeight);
            }).ToList();

            return filtered;
            //return shapes;
        }

        private static IEnumerable<CapturedShape> ClassifySegmentsOld(PathShape s, int page)
        {
            // Example: detect thin rectangles as lines
            foreach (var seg in s.Segments)
            {
                if (seg.Op == PathOperation.Rect)
                {
                    float w = F(seg.W), h = F(seg.H);
                    float thin = Math.Min(w, h), longSide = Math.Max(w, h);
                    if (thin <= 2 && longSide > 6)
                    {
                        if (w > h)
                            yield return new CapturedShape(page, ShapeKind.LineH,
                                new RectangleF(F(seg.X), F(seg.Y + h / 2), w, F(seg.LineWidth)),
                                Visible(seg), F(seg.LineWidth), new() { seg });
                        else
                            yield return new CapturedShape(page, ShapeKind.LineV,
                                new RectangleF(F(seg.X + w / 2), F(seg.Y), F(seg.LineWidth), h),
                                Visible(seg), F(seg.LineWidth), new() { seg });
                    }
                    else
                    {
                        yield return new CapturedShape(
                            page, 
                            ShapeKind.Rectangle,
                            new RectangleF(
                                F(seg.X), F(seg.Y), w, h
                            ),
                            Visible(seg),
                            F(seg.LineWidth), 
                            new() { seg }
                        );
                    }
                }
                else if (seg.Op == PathOperation.LineTo)
                {
                    yield return new CapturedShape(
                        page, 
                        IsHorizontal(seg) ? ShapeKind.LineH : ShapeKind.LineV,
                        new RectF(
                            Math.Min(F(seg.X1), F(seg.X2)), 
                            Math.Min(F(seg.Y1), F(seg.Y2)),
                            Math.Abs(F(seg.X2) - F(seg.X1)), 
                            Math.Abs(F(seg.Y2) - F(seg.Y1))
                        ),
                        Visible(seg), 
                        F(seg.LineWidth), 
                        new() { seg }
                    );
                }
            }
        }

        private static IEnumerable<CapturedShape> ClassifySegments(PathShape s, int page)
        {
            // We're only interested (for now) in paths made of exactly 5 segments:
            // MoveTo + LineTo + LineTo + LineTo + ClosePath
            /*
            if (s.Segments.Count != 5)
                yield break;
            */
            // Count operation types
            int moveToCount = s.Segments.Count(seg => seg.Op == PathOperation.MoveTo);
            int lineToCount = s.Segments.Count(seg => seg.Op == PathOperation.LineTo);
            int closeCount = s.Segments.Count(seg => seg.Op == PathOperation.ClosePath);

            // plain rectangle
/*
            if (moveToCount != 1 || lineToCount != 3 || closeCount != 1)
                yield break;
*/
            // Gather coordinates only from MoveTo and LineTo (ignore ClosePath)
            var points = s.Segments
                .Where(seg => seg.Op == PathOperation.MoveTo || seg.Op == PathOperation.LineTo)
                .Select(seg => new PointF(F(seg.X1), F(seg.Y1)))
                .ToList();

            if (points.Count < 4)
                yield break; // not enough to define rectangle

            // Calculate bounding box
            float left = points.Min(p => p.X);
            float right = points.Max(p => p.X);
            float bottom = points.Min(p => p.Y);
            float top = points.Max(p => p.Y);

            // Normalize dimensions
            float width = right - left;
            float height = top - bottom;

            // Round to integers
            left = (float)Math.Floor(left);
            right = (float)Math.Ceiling(right);
            bottom = (float)Math.Floor(bottom);
            top = (float)Math.Ceiling(top);

            // Ensure valid geometry (min 1×1)
            if (Math.Abs(width) < 1) right = left + 1;
            if (Math.Abs(height) < 1) top = bottom + 1;

            // Recalculate after correction
            width = right - left;
            height = top - bottom;

            // Decide shape kind
            ShapeKind kind;
            if (height < 5f) kind = ShapeKind.LineH;
            else if (width < 5f) kind = ShapeKind.LineV;
            else kind = ShapeKind.Rectangle;

            // Create CapturedShape
            var bounds = new RectF(left, bottom, width, height);

            //float avgLineWidth = s.Segments.Average(seg => F(seg.LineWidth));
            //bool anyStroke = s.Segments.Any(seg => B(seg.Stroke));
            //bool anyFill = s.Segments.Any(seg => B(seg.Fill));
            //bool visible = (anyStroke && avgLineWidth > 0f) || anyFill;

            var (visible, lw) = StyleInfo(s);
            yield return new CapturedShape(page, kind, bounds, visible, lw, s.Segments.ToList());

        }

        private static (bool Visible, float LineWidth) StyleInfo(PathShape s)
        {
            var st = s.Style;
            float lw = F(st?.LineWidth);
            bool stroke = B(st?.Stroke);
            bool fill = B(st?.Fill);
            bool visible = (stroke && lw > 0f) || fill;
            return (visible, lw);
        }


        private static bool IsHorizontal(PathSegment s) => Math.Abs(F(s.Y1 - s.Y2)) <= 0.75f;
        private static bool Visible(PathSegment s) => (B(s.Stroke) && s.LineWidth > 0) || B(s.Fill);
        
    }

}
