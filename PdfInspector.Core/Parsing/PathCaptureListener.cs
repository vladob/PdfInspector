using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using PdfInspector.Domain.Model;
using System.Diagnostics;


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
        private const float SMALL_SHAPE_MAX_SIZE = 20.0f;
        private const int COMPLEX_SHAPE_MIN_SEGMENTS = 6;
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

            if (type != EventType.RENDER_PATH)
            {
                //Debug.WriteLine($"PathCaptureListener: Unexpected event type: {type.GetType()}");
                return;
            }

            PathRenderInfo pathInfo = (PathRenderInfo)data;
            iText.Kernel.Pdf.Canvas.CanvasGraphicsState gs = pathInfo.GetGraphicsState();

            PathRenderInfo info = (PathRenderInfo)data;

            List<PathSegment> segments = new List<PathSegment>();

            // Enumerate subpaths and their segments; the segment API in 9.x exposes base points.
            iText.Kernel.Geom.Path path = info.GetPath();
            if (path == null) return;

            IList<Subpath> subpaths = path.GetSubpaths();

            int op = info.GetOperation();
            bool doStroke = (op == PathRenderInfo.STROKE || op == PathRenderInfo.STROKE);
            bool doFill = (op == PathRenderInfo.FILL || op == PathRenderInfo.FILL);

            // Stroke / fill visibility heuristics
            float lw = gs.GetLineWidth();         // 0 => invisible stroke
            float strokeAlpha = gs.GetStrokeOpacity();     // 0 => fully transparent
            float fillAlpha = gs.GetFillOpacity();       // 0 => fully transparent
            iText.Kernel.Colors.Color fillColor = gs.GetFillColor();
            iText.Kernel.Colors.Color strokeColor = gs.GetStrokeColor();
            bool ctm = gs.GetCtm().ToString() != "0 0 0 0 0 0";   // crude check for non-empty color

            PathStyle style = new PathStyle(
                LineWidth: lw,
                Stroke: doStroke && lw > 0f && strokeAlpha > 0f,
                Fill: doFill && fillAlpha > 0f,
                DashArray: Array.Empty<float>(),
                DashPhase: 0
            );

            string opName = op switch
            {
                PathRenderInfo.FILL => "FILL",
                PathRenderInfo.STROKE => "STROKE",
                PathRenderInfo.NO_OP => "NO_OP",
                _ => "UNKNOWN"
            };

            foreach (Subpath? subpath in subpaths)
            {
                IList<IShape> segs = subpath.GetSegments();
                if (segs == null || segs.Count == 0) continue;

                // Start with a MoveTo at the first base point (if present)
                IList<Point> firstPts = segs[0].GetBasePoints();
                if (firstPts != null && firstPts.Count > 0)
                {
                    Vector p0 = TransformPoint(firstPts[0], info.GetCtm());
                    segments.Add(new PathSegment(PathOperation.MoveTo, p0.Get(0), p0.Get(1)));
                }

                // Convert remaining segments to LineTo / CurveTo based on how many base points they have

                foreach (IShape? seg in segs)
                {
                    IList<Point> pts = seg.GetBasePoints() ?? Array.Empty<Point>().ToList();
                    int pointOrder=0;
                    foreach (Point? point in pts)
                    {
                        Vector p = TransformPoint(point, info.GetCtm());
                        pointOrder++;
                    }

                    if (pts.Count == 1)
                    {
                        // simple line segment (end point)
                        Vector p = TransformPoint(pts[0], info.GetCtm());
                        segments.Add(new PathSegment(PathOperation.LineTo, p.Get(0), p.Get(1)));
                    }
                    else if (pts.Count == 2)
                    {
                        // In iText 9.x, lines may report two base points (start,end).
                        // Treat as a line to the SECOND point (we already emitted a MoveTo for the first).
                        Vector p2 = TransformPoint(pts[1], info.GetCtm());
                        segments.Add(new PathSegment(PathOperation.LineTo, p2.Get(0), p2.Get(1)));
                    }
                    else if (pts.Count >= 3 && pts.Count <= COMPLEX_SHAPE_MIN_SEGMENTS)
                    {
                        // true cubic (or higher) curve → only case we mark as CurveTo
                        Vector p1 = TransformPoint(pts[0], info.GetCtm());
                        Vector p2 = TransformPoint(pts[1], info.GetCtm());
                        Vector p3 = TransformPoint(pts[2], info.GetCtm());
                        segments.Add(new PathSegment(PathOperation.CurveTo, p1.Get(0), p1.Get(1), p2.Get(0), p2.Get(1), p3.Get(0), p3.Get(1)));
                    }

                }

                // If the subpath is closed, add a ClosePath marker
                if (subpath.IsClosed())
                {
                    segments.Add(new PathSegment(PathOperation.ClosePath, 0, 0));
                }
                else
                {
                    segments.Add(new PathSegment(PathOperation.Unknown, 0, 0));
                }
            }
            PathShape shape = new PathShape { Page = _pageIndex, Style = style };
            shape.Segments.AddRange(segments);
            _currentPageShapes.Add(shape);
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
        public static List<PathShape> Extract(PdfDocument pdf)
        {
            List<PathShape> all = new List<PathShape>();
            PathCaptureListener listener = new PathCaptureListener();
            PdfCanvasProcessor processor = new PdfCanvasProcessor(listener);

            for (int p = 1; p <= pdf.GetNumberOfPages(); p++)
            {
                listener.BeginPage(p);
                processor.ProcessPageContent(pdf.GetPage(p));
                // take snapshot of this page's shapes
                all.AddRange(listener.Shapes);
            }
            return all;
        }
    }
}
