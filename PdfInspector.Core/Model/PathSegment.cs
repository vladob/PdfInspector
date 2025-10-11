using System;
using System.Collections.Generic;

namespace PdfInspector.Core.Model
{
    public enum PathOperation { MoveTo, LineTo, CurveTo, ClosePath, Rect, Unknown }

    public record PathSegment(PathOperation Op, float X1, float Y1, float? X2 = null, float? Y2 = null, float? X3 = null, float? Y3 = null);

    public record PathStyle(float LineWidth, bool Stroke, bool Fill, float[] DashArray, float DashPhase);

    public class PathShape
    {
        public int Page { get; init; }
        public List<PathSegment> Segments { get; set; } = new();
        public PathStyle Style { get; init; } = new(1, true, false, Array.Empty<float>(), 0);
    }

    public record DetectedRect(int Page, float Left, float Top, float Right, float Bottom, float LineWidth);
}
