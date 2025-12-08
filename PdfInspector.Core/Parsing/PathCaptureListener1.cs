using iText.Kernel.Geom; // For Matrix/Point
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using PdfInspector.Domain.Model;
using System.Drawing;

namespace PdfInspector.Core.Parsing
{
    public class PathCaptureListener1(ExtractionOptions options) : IEventListener
    {
        public List<CapturedShape> Shapes { get; } = [];
        public ExtractionOptions Options { get; } = options;

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_PATH) return;

            PathRenderInfo renderInfo = (PathRenderInfo)data;
            Matrix ctm = renderInfo.GetCtm();
            iText.Kernel.Geom.Path pathData = renderInfo.GetPath();

            // Check operation (Stroke, Fill, etc.) to determine style
            // Note: iText 7.x RENDER_PATH often fires before the operator (S/f/B) is known in some contexts,
            // but we can infer basic style or default to black/stroke for now.
            // For rigorous color extraction, we would look at the GraphicState, but we'll stick to geometry here.
            PathStyle style = new(renderInfo.GetLineWidth(), "Black", "None");

            foreach (Subpath subpath in pathData.GetSubpaths())
            {
                List<PathSegment> segments = [];
                List<PointF> allPoints = [];

                foreach (IShape segment in subpath.GetSegments())
                {
                    // 1. Transform points from PDF space to Page space
                    IList<iText.Kernel.Geom.Point> iTextPoints = segment.GetBasePoints();
                    List<PointF> transformedPoints = [.. iTextPoints.Select(p => TransformPoint(p, ctm))];

                    allPoints.AddRange(transformedPoints);

                    // 2. Map Operation
                    PathOperation op = segment switch
                    {
                        iText.Kernel.Geom.Line => PathOperation.LineTo,
                        iText.Kernel.Geom.BezierCurve => PathOperation.CurveTo,
                        _ => PathOperation.MoveTo
                    };

                    segments.Add(new PathSegment(op, transformedPoints));
                }

                if (segments.Count == 0 || allPoints.Count == 0) continue;

                // 3. Optimization Check (Complex logos)
                if (segments.Count > Options.IgnoreShapesWithMoreSegmentsThen) continue;

                // 4. Calculate Bounds
                float minX = allPoints.Min(p => p.X);
                float maxX = allPoints.Max(p => p.X);
                float minY = allPoints.Min(p => p.Y);
                float maxY = allPoints.Max(p => p.Y);

                PdfRect rect = new(minX, maxY, maxX, minY);

                // 5. Determine Kind based on Geometry rules
                ShapeKind kind;

                // Rule: Any shape having just two points (1 segment, line)
                if (allPoints.Count == 2)
                {
                    float deltaX = Math.Abs(allPoints[0].X - allPoints[1].X);
                    float deltaY = Math.Abs(allPoints[0].Y - allPoints[1].Y);

                    if (deltaY < 1.0f) kind = ShapeKind.LineH;
                    else if (deltaX < 1.0f) kind = ShapeKind.LineV;
                    else kind = ShapeKind.LineV; // Or generic Line if you add it to Enum. Mapping diagonal to LineV/Polyline for now.
                }
                else
                {
                    // It is a polyline, rectangle, or curve
                    // If it is closed (start == end) and has 4 points (5 including close), it might be a rect,
                    // but we will let the Analyzer handle specific Rectangle logic or leave it as Polyline.
                    // For this step, simply:
                    kind = subpath.IsClosed() ? ShapeKind.Rectangle : ShapeKind.Polyline;
                }

                Shapes.Add(new CapturedShape(kind, segments, rect, style));
            }
        }

        private static PointF TransformPoint(iText.Kernel.Geom.Point p, Matrix ctm)
        {
            Vector v = new Vector((float)p.GetX(), (float)p.GetY(), 1).Cross(ctm);
            return new PointF(v.Get(0), v.Get(1));
        }

        public ICollection<EventType> GetSupportedEvents() => [EventType.RENDER_PATH];
    }
}