using iText.Kernel.Geom; // For Matrix/Point
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using PdfInspector.Domain.Model;
using System.Drawing;
using Point = iText.Kernel.Geom.Point;

namespace PdfInspector.Core.Parsing
{
    public class PathCaptureListener(ExtractionOptions options) : IEventListener
    {
        public List<CapturedShape> Shapes { get; } = [];
        public List<DebugPoints> DebugInfo { get; } = [];

        public ExtractionOptions Options { get; set; } = options;

        private ShapeKind kind = ShapeKind.Undefined;

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_PATH) return;

            PathRenderInfo renderInfo = (PathRenderInfo)data;
            Matrix ctm = renderInfo.GetCtm(); // Current Transformation Matrix
            iText.Kernel.Geom.Path pathData = renderInfo.GetPath();

            int debugPathDataHash = pathData.GetHashCode();
            int debugSubPathHash = 0;
            int debugSegmentHash = 0;
            int debugPointHash = 0;
            float debugPointX = 0;
            float debugPointY = 0;

            double debugLinearApproximationX = 0;
            double debugLinearApproximationY = 0;


            IList<Point>? debugLinearApproximation = null;

            List<PathSegment> segments = [];

            // Track bounds on the fly
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;

            PathStyle style = new(renderInfo.GetLineWidth(), "Black", "None");

            foreach (Subpath? subpath in pathData.GetSubpaths())
            {
                List<PointF> allPoints = [];

                debugSubPathHash = subpath.GetHashCode();
                debugLinearApproximation = subpath.GetPiecewiseLinearApproximation();

                if (debugLinearApproximation != null && debugLinearApproximation.Count > 0)
                {
                    for (int i = 0; i < debugLinearApproximation.Count; i++)
                    {
                        debugLinearApproximationX = debugLinearApproximation[i].GetX();
                        debugLinearApproximationY = debugLinearApproximation[i].GetY();

                        DebugInfo .Add(new DebugPoints
                        {
                            kind = "LinearApproximation",
                            PathDataHash = debugPathDataHash,
                            SubPathHash = debugSubPathHash,
                            SegmentHash = debugSegmentHash,
                            PointHash = debugPointHash,
                            PointX = (float)debugLinearApproximation[i].GetX(),
                            PointY = (float)debugLinearApproximation[i].GetY()
                        });
                    }
                }



                foreach (IShape? segment in subpath.GetSegments())
                {
                    debugSegmentHash = segment.GetHashCode();
                    // Convert iText points to our Domain PointF


                    IList<Point> pts = segment.GetBasePoints();

                    Vector tp0 = TransformPoint(pts[0], ctm);
                    Vector tp1 = TransformPoint(pts[1], ctm);

                    PointF pp0 = TransformPoint2(pts[0], ctm);
                    PointF pp1 = TransformPoint2(pts[1], ctm);



                    //List<System.Drawing.PointF> points = new List<System.Drawing.PointF>();

                    //List<System.Drawing.PointF> points = [.. segment.GetBasePoints().Select(p => TransformPoint(p, ctm))];
                    List<System.Drawing.PointF> points = [.. segment.GetBasePoints().Select(p => TransformPoint2(p, ctm))];

                    // Update bounds
                    foreach (System.Drawing.PointF p in points)
                    {
                        debugPointHash = p.GetHashCode();
                        debugPointX = p.X;
                        debugPointY = p.Y;

                        DebugInfo.Add(new DebugPoints
                        {
                            kind = "BasePoints",
                            PathDataHash = debugPathDataHash,
                            SubPathHash = debugSubPathHash,
                            SegmentHash = debugSegmentHash,
                            PointHash = debugPointHash,
                            PointX = debugPointX,
                            PointY = debugPointY
                        });

                        if (p.X < minX) minX = p.X;
                        if (p.Y < minY) minY = p.Y;
                        if (p.X > maxX) maxX = p.X;
                        if (p.Y > maxY) maxY = p.Y;
                    }

                    // Map iText operation to our Enum
                    // (Simplified mapping based on segment type)
                    PathOperation op = segment switch
                    {
                        iText.Kernel.Geom.Line _ => PathOperation.LineTo,
                        iText.Kernel.Geom.BezierCurve _ => PathOperation.CurveTo,
                        _ => PathOperation.MoveTo // Fallback
                    };

                    segments.Add(new PathSegment(op, points));
                }
            }

            if (segments.Count == 0) return;

            // --- OPTIMIZATION CHECK ---
            float width = maxX - minX;
            float height = maxY - minY;

            if (segments.Count > Options.IgnoreShapesWithMoreSegmentsThen)
            {
                // Ignore small, complex logos/icons
                return;
            }
            // --------------------------

            // Add to results
            PdfRect pdfRect = new(minX, maxY, maxX, minY);

            // Create a basic style (you can expand this later with color info)
           // PathStyle style = new(1.0f, "Black", "None");

            // Decide shape kind

            if (Options.TreatThinRectanglesAsLines && width > Options.MinimumRectangleWidth && height > Options.MinimumRectangleHeight) 
                kind = ShapeKind.Rectangle;
            else if (height > width) 
                kind = ShapeKind.LineV;
            else if (width > height) 
                kind = ShapeKind.LineH;

            Shapes.Add(new CapturedShape(kind, segments, pdfRect, style));
        }

        private static Vector TransformPoint(iText.Kernel.Geom.Point p, iText.Kernel.Geom.Matrix ctm)
        {
            // Build a homogeneous vector and apply the current transformation matrix (CTM).
            return new Vector((float)p.GetX(), (float)p.GetY(), 1).Cross(ctm);
        }

        private static System.Drawing.PointF TransformPoint2(iText.Kernel.Geom.Point p, iText.Kernel.Geom.Matrix ctm)
        {
            // Build a homogeneous vector and apply the current transformation matrix (CTM).
            Vector v = new Vector((float)p.GetX(), (float)p.GetY(), 1).Cross(ctm);
            return new System.Drawing.PointF(v.Get(0), v.Get(1));
        }

        public ICollection<EventType> GetSupportedEvents()
        {
            return [EventType.RENDER_PATH];
        }
    }
}