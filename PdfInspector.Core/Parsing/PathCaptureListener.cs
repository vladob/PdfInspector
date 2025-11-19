using iText.Kernel.Geom; // For Matrix/Point
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using PdfInspector.Domain.Model;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PdfInspector.Core.Parsing
{
    public class PathCaptureListener : IEventListener
    {
        public List<CapturedShape> Shapes { get; } = [];

        // Optimization Thresholds
        private const float SMALL_SHAPE_MAX_SIZE = 20.0f;
        private const int COMPLEX_SHAPE_MIN_SEGMENTS = 6;

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_PATH) return;

            PathRenderInfo renderInfo = (PathRenderInfo)data;
            Matrix ctm = renderInfo.GetCtm(); // Current Transformation Matrix
            iText.Kernel.Geom.Path pathData = renderInfo.GetPath();

            List<PathSegment> segments = [];

            // Track bounds on the fly
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;

            foreach (Subpath? subpath in pathData.GetSubpaths())
            {
                foreach (IShape? segment in subpath.GetSegments())
                {
                    // Convert iText points to our Domain PointF
                    List<System.Drawing.PointF> points = [.. segment.GetBasePoints().Select(p => TransformPoint(p, ctm))];

                    // Update bounds
                    foreach (System.Drawing.PointF p in points)
                    {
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

            if (segments.Count > COMPLEX_SHAPE_MIN_SEGMENTS &&
                width < SMALL_SHAPE_MAX_SIZE &&
                height < SMALL_SHAPE_MAX_SIZE)
            {
                // Ignore small, complex logos/icons
                return;
            }
            // --------------------------

            // Add to results
            PdfRect pdfRect = new PdfRect(minX, minY, width, height);

            // Create a basic style (you can expand this later with color info)
            PathStyle style = new PathStyle(1.0f, "Black", "None");

            // Decide shape kind
            ShapeKind kind = ShapeKind.Undefined;
            if (width > 5f && height > 5f) kind = ShapeKind.Rectangle;
            else if (height > width) kind = ShapeKind.LineV;
            else if (width > height) kind = ShapeKind.LineH;

            Shapes.Add(new CapturedShape(kind, segments, pdfRect, style));
        }

        private System.Drawing.PointF TransformPoint(iText.Kernel.Geom.Point p, Matrix ctm)
        {
            // Apply the transformation matrix to get absolute page coordinates
            double x = p.x * ctm.Get(0) + p.y * ctm.Get(2) + ctm.Get(4);
            double y = p.x * ctm.Get(1) + p.y * ctm.Get(3) + ctm.Get(5);
            return new System.Drawing.PointF((float)x, (float)y);
        }

        public ICollection<EventType> GetSupportedEvents()
        {
            return [EventType.RENDER_PATH];
        }
    }
}