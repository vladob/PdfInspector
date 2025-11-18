using System.Drawing;
using PdfInspector.Domain.Model;

namespace PdfInspector.Core.Analysis
{
    public enum SimpleShapeKind { Rectangle, Line, Polyline, Curvy, Unknown }

    public sealed class SimpleShape
    {
        public SimpleShapeKind Kind { get; init; }
        public int Page { get; init; }
        public RectangleF Bounds { get; init; } // in PDF points, page coords
        public PathStyle? Style { get; init; }
        // For lines, Endpoints is set
        public (PointF A, PointF B)? Endpoints { get; init; }
    }
}
