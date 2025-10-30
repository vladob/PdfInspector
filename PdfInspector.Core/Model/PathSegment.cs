using System;
using System.Collections.Generic;

namespace PdfInspector.Core.Model
{

    public enum PathOperation
    {
        MoveTo,     // m
        LineTo,     // l
        CurveTo,    // c (cubic Bezier)
        ClosePath,  // h
        Rect,       // re
        Unknown
    }

    // For Move/Line: X1,Y1 used
    // For Rect: X1=left, Y1=bottom, X2=width, Y2=height
    // For Curve: X1,Y1 (cp1), X2,Y2 (cp2), X3,Y3 (end)
    public record PathSegment(
        PathOperation Op,
        float X1, float Y1,
        float? X2 = null, 
        float? Y2 = null,
        float? X3 = null, 
        float? Y3 = null,
        bool? Fill = null,
        float? H = null,
        float? W = null,
        float? LineWidth = null,
        bool? Stroke = null,
        float? X = null,
        float? Y = null
    );

    public record PathStyle(
        float LineWidth,
        bool? Stroke,
        bool? Fill,
        float[] DashArray,
        float DashPhase
    );

    public class PathShapeOld
    {
        public int Page { get; init; }
        public List<PathSegment> Segments { get; } = new();
        public PathStyle Style { get; init; } = new(1, Stroke: true, Fill: false, Array.Empty<float>(), 0);
    }

    public class PathShape
    {
        public int Page { get; init; }
        public List<PathSegment> Segments { get; } = new();
        public PathStyle Style { get; init; } = new PathStyle(1f, true, false, Array.Empty<float>(), 0f);
    }

    // DTO for the flattened rows
    public class FlatSegment
    {
        public int ParentSegment { get; init; }   // index of the path
        public PathOperation Op { get; init; }
        public double? X1 { get; init; }
        public double? Y1 { get; init; }
        public double? X2 { get; init; }
        public double? Y2 { get; init; }
        public double? X3 { get; init; }
        public double? Y3 { get; init; }

        public float LineWidth { get; init; }
        public bool Stroke { get; init; }
        public bool Fill { get; init; }
        public int DashArrayCount { get; init; }
        public float DashPhase { get; init; }

        // Nice debugger string
        public override string ToString() =>
            $"PathSegment {{ ParentSegment = {ParentSegment}, Op = {Op}, X1 = {X1}, Y1 = {Y1}, X2 = {X2}, Y2 = {Y2}, X3 = {X3}, Y3 = {Y3} }}";
    }

    // Optional: convenience for later rectangle detection overlays
    public record DetectedRect(int Page, float Left, float Top, float Right, float Bottom, float LineWidth);
}
