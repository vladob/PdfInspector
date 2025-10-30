using iText.Commons.Actions.Contexts;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using PdfInspector.Core.Model;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PdfInspector.Core.Parsing
{
    /// <summary>
    /// iText7 9.x compatible path listener.
    /// Captures vector paths (stroke/fill) and flattens to points in page space (PDF points).
    /// NOTE: This is a conservative implementation that avoids internal enums/types
    /// that changed between 8.x and 9.x.
    /// </summary>
    public class PathCaptureListener : IEventListener
    {
        private readonly List<PathShape> _currentPageShapes = new();
        private int _pageIndex;

        /// <summary>Shapes from the current page only. Call BeginPage before processing each page, then read Shapes and clear if needed.</summary>
        public IReadOnlyList<PathShape> Shapes => _currentPageShapes;

        public void BeginPage(int pageIndex)
        {
            _pageIndex = pageIndex;     // 1-based page index (your choice)
            _currentPageShapes.Clear(); // reset per page
        }

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_PATH) return;

            var pathInfo = (PathRenderInfo)data;
            var gs = pathInfo.GetGraphicsState();

            var info = (PathRenderInfo)data;

            var segments = new List<PathSegment>();

            // Enumerate subpaths and their segments; the segment API in 9.x exposes base points.
            var path = info.GetPath();
            if (path == null) return;

            foreach (var subpath in path.GetSubpaths())
            {
                var segs = subpath.GetSegments();
                if (segs == null || segs.Count == 0) continue;

                // Start with a MoveTo at the first base point (if present)
                var firstPts = segs[0].GetBasePoints();
                if (firstPts != null && firstPts.Count > 0)
                {
                    var p0 = TransformPoint(firstPts[0], info.GetCtm());
                    segments.Add(new PathSegment(PathOperation.MoveTo, p0.Get(0), p0.Get(1)));
                }

                // Convert remaining segments to LineTo / CurveTo based on how many base points they have
                foreach (var seg in segs)
                {
                    var pts = seg.GetBasePoints() ?? Array.Empty<Point>().ToList();

                    if (pts.Count == 1)
                    {
                        // simple line segment (end point)
                        var p = TransformPoint(pts[0], info.GetCtm());
                        segments.Add(new PathSegment(PathOperation.LineTo, p.Get(0), p.Get(1)));
                    }
                    else if (pts.Count == 2)
                    {
                        // In iText 9.x, lines may report two base points (start,end).
                        // Treat as a line to the SECOND point (we already emitted a MoveTo for the first).
                        var p2 = TransformPoint(pts[1], info.GetCtm());
                        segments.Add(new PathSegment(PathOperation.LineTo, p2.Get(0), p2.Get(1)));
                    }
                    else if (pts.Count >= 3)
                    {
                        // true cubic (or higher) curve → only case we mark as CurveTo
                        var p1 = TransformPoint(pts[0], info.GetCtm());
                        var p2 = TransformPoint(pts[1], info.GetCtm());
                        var p3 = TransformPoint(pts[2], info.GetCtm());
                        segments.Add(new PathSegment(PathOperation.CurveTo, p1.Get(0), p1.Get(1), p2.Get(0), p2.Get(1), p3.Get(0), p3.Get(1)));
                    }

                }

                // If the subpath is closed, add a ClosePath marker
                if (subpath.IsClosed())
                {
                    segments.Add(new PathSegment(PathOperation.ClosePath, 0, 0));
                }
            }

            // Style info (APIs moved in 9.x; use what’s still available)
            // Line width is still accessible; dash pattern access is more involved in 9.x,
            // so we omit dash details for now.
/*
            float lineWidth;
            try
            {
                // Try the 9.x way first
                lineWidth = info.GetGraphicsState()?.GetLineWidth() ?? 1f;
            }
            catch
            {
                // Fallback to legacy accessor if present
                try { lineWidth = info.GetLineWidth(); }
                catch { lineWidth = 1f; }
            }
*/
            // Stroke/fill detection changed between versions. In 9.x we still can inspect operation int,
            // but constants moved. We conservatively set stroke=true if lineWidth > 0.
            //bool stroke = lineWidth > 0.0f;
            //bool fill = false;

            // Which ops are requested for this path?
            var op = info.GetOperation();
            bool doStroke = (op == PathRenderInfo.STROKE || op == PathRenderInfo.STROKE);
            bool doFill = (op == PathRenderInfo.FILL || op == PathRenderInfo.FILL);

            // Stroke / fill visibility heuristics
            float lw = gs.GetLineWidth();         // 0 => invisible stroke
            float strokeAlpha = gs.GetStrokeOpacity();     // 0 => fully transparent
            float fillAlpha = gs.GetFillOpacity();       // 0 => fully transparent

            var style = new PathStyle(
                LineWidth: lw,
                Stroke: doStroke && lw > 0f && strokeAlpha > 0f,
                Fill: doFill && fillAlpha > 0f,
                DashArray: Array.Empty<float>(),
                DashPhase: 0
            );

            var shape = new PathShape { Page = _pageIndex, Style = style };
            shape.Segments.AddRange(segments);
            _currentPageShapes.Add(shape);

            //_currentPageShapes.Add(new PathShape { Page = _pageIndex, Style = style, Segments = segments });
        }

        public ICollection<EventType> GetSupportedEvents() => new[] { EventType.RENDER_PATH };

        private static Vector TransformPoint(iText.Kernel.Geom.Point p, iText.Kernel.Geom.Matrix ctm)
        {
            // Build a homogeneous vector and apply the current transformation matrix (CTM).
            return new Vector((float)p.GetX(), (float)p.GetY(), 1).Cross(ctm);
        }

    }

    public static class PdfPathExtractor
    {
        /// <summary>
        /// Extract shapes for every page using the 9.x PdfCanvasProcessor(listener) API.
        /// </summary>
        public static List<PathShape> Extract(string pdfPath)
        {
            var all = new List<PathShape>();

            using var pdf = new PdfDocument(new PdfReader(pdfPath));
            var listener = new PathCaptureListener();
            var processor = new PdfCanvasProcessor(listener);

            for (int p = 1; p <= pdf.GetNumberOfPages(); p++)
            {
                listener.BeginPage(p);
                processor.ProcessPageContent(pdf.GetPage(p));
                // take snapshot of this page's shapes
                all.AddRange(listener.Shapes);
            }

            return all;
        }

        /// <summary>
        /// (Optional) stub for rectangle detection; fill later as needed.
        /// </summary>
        public static List<DetectedRect> DetectRectangles(IEnumerable<PathShape> shapes, float epsilon = 0.75f, float minWidth = 0.25f)
        {
            // TODO: implement H/V snapping + merging + 4-corner cycles.
            return new List<DetectedRect>();
        }
    }
}
