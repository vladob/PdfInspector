using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using PdfInspector.Core.Model;

namespace PdfInspector.Core.Analysis
{
    public enum SimpleShapeKind { Rectangle, Line, Polyline, Curvy, Unknown }

    public sealed class SimpleShape
    {
        public SimpleShapeKind Kind { get; init; }
        public int Page { get; init; }
        public RectangleF Bounds { get; init; } // in PDF points, page coords
        public PathStyle Style { get; init; }
        // For lines, Endpoints is set
        public (PointF A, PointF B)? Endpoints { get; init; }
    }

    public static class PathShapeAnalyzer
    {
        // Tunables
        private const float OrthoTol = 0.75f;     // max deviation from H/V (points)
        private const float MinLineLen = 6f;      // very short dashes are usually noise
        private const float MinRectEdge = 4f;     // ignore tiny boxes (glyph outlines)
        private const float CollinearMergeTol = 0.5f;

        public static List<SimpleShape> Analyze(IEnumerable<PathShape> shapes)
        {
            var result = new List<SimpleShape>();
            /*
                        foreach (var s in shapes)
                        {
                            // If any curve present, mark Curvy and (for v1) skip
                            if (s.Segments.Any(seg => seg.Op == PathOperation.CurveTo))
                            {
                                result.Add(new SimpleShape
                                {
                                    Kind = SimpleShapeKind.Curvy,
                                    Page = s.Page,
                                    Bounds = TightBoundsApprox(s),
                                    Style = s.Style
                                });
                                continue;
                            }

                            // If we find any rect op, prefer that (most PDFs emit 're' for tables)
                            var rectSeg = s.Segments.FirstOrDefault(seg => seg.Op == PathOperation.Rect);
                            if (rectSeg is not null)
                            {
                                var r = RectFromRectOp(rectSeg);
                                if (r.Width >= MinRectEdge && r.Height >= MinRectEdge)
                                {
                                    result.Add(new SimpleShape
                                    {
                                        Kind = SimpleShapeKind.Rectangle,
                                        Page = s.Page,
                                        Bounds = r,
                                        Style = s.Style
                                    });
                                    continue;
                                }
                            }

                            // Build a polyline from Move/Line/Close
                            var pts = CollectPolylinePoints(s);
                            if (pts.Count == 0)
                            {
                                // fall back to bounds
                                result.Add(new SimpleShape
                                {
                                    Kind = SimpleShapeKind.Unknown,
                                    Page = s.Page,
                                    Bounds = TightBoundsApprox(s),
                                    Style = s.Style
                                });
                                continue;
                            }

                            // Try axis-aligned single line
                            if (pts.Count == 2)
                            {
                                var a = pts[0]; var b = pts[1];
                                float dx = b.X - a.X, dy = b.Y - a.Y;
                                var len = (float)Math.Sqrt(dx * dx + dy * dy);
                                if (len >= MinLineLen && (IsHorizontal(dy) || IsVertical(dx)))
                                {
                                    var bounds = NormalizeRect(a.X, a.Y, b.X, b.Y);
                                    // inflate by line width a bit so it’s visible as a region if needed
                                    if (s.Style != null && s.Style.LineWidth > 0)
                                    {
                                        bounds.Inflate(s.Style.LineWidth * 0.5f, s.Style.LineWidth * 0.5f);
                                    }

                                    result.Add(new SimpleShape
                                    {
                                        Kind = SimpleShapeKind.Line,
                                        Page = s.Page,
                                        Bounds = bounds,
                                        Style = s.Style,
                                        Endpoints = (a, b)
                                    });
                                    continue;
                                }
                            }

                            // Try rectangle from H/V orthogonal closed poly
                            if (IsClosedRectangle(pts, out var rect))
                            {
                                if (rect.Width >= MinRectEdge && rect.Height >= MinRectEdge)
                                {
                                    result.Add(new SimpleShape
                                    {
                                        Kind = SimpleShapeKind.Rectangle,
                                        Page = s.Page,
                                        Bounds = rect,
                                        Style = s.Style
                                    });
                                    continue;
                                }
                            }

                            // Else, generic polyline
                            result.Add(new SimpleShape
                            {
                                Kind = SimpleShapeKind.Polyline,
                                Page = s.Page,
                                Bounds = BoundsFromPoints(pts),
                                Style = s.Style
                            });
                        }
            */

            foreach (var s in shapes)
            {
                bool hasCurve = s.Segments.Any(seg => seg.Op == PathOperation.CurveTo);

                // Prefer explicit 're'
                var rectSeg = s.Segments.FirstOrDefault(seg => seg.Op == PathOperation.Rect);
                if (rectSeg is not null)
                {
                    var r = RectFromRectOp(rectSeg);
                    if (r.Width >= MinRectEdge && r.Height >= MinRectEdge)
                    {
                        result.Add(new SimpleShape
                        {
                            Kind = SimpleShapeKind.Rectangle,
                            Page = s.Page,
                            Bounds = r,
                            Style = s.Style
                        });
                        continue;
                    }
                }

                // Build polyline ONLY from linear ops (ignore curves)
                var pts = CollectPolylinePointsLinearOnly(s); // NEW helper below

                // Try axis-aligned single line from H/V extent (even if more than 2 points)
                if (pts.Count >= 2)
                {
                    // Compress collinear to endpoints
                    var endpoints = EndpointsOfLongestHVRun(pts); // NEW helper below
                    if (endpoints.HasValue)
                    {
                        var (a, b) = endpoints.Value;
                        float dx = b.X - a.X, dy = b.Y - a.Y;
                        var len = (float)Math.Sqrt(dx * dx + dy * dy);
                        if (len >= MinLineLen && (IsHorizontal(dy) || IsVertical(dx)))
                        {
                            var bounds = NormalizeRect(a.X, a.Y, b.X, b.Y);
                            if (s.Style != null && s.Style.LineWidth > 0)
                                bounds.Inflate(s.Style.LineWidth * 0.5f, s.Style.LineWidth * 0.5f);

                            result.Add(new SimpleShape
                            {
                                Kind = SimpleShapeKind.Line,
                                Page = s.Page,
                                Bounds = bounds,
                                Style = s.Style,
                                Endpoints = (a, b)
                            });
                            continue;
                        }
                    }
                }

                // Try orthogonal closed rectangle (using only linear points)
                if (pts.Count >= 4 && IsClosedRectangle(pts, out var rect))
                {
                    if (rect.Width >= MinRectEdge && rect.Height >= MinRectEdge)
                    {
                        result.Add(new SimpleShape
                        {
                            Kind = SimpleShapeKind.Rectangle,
                            Page = s.Page,
                            Bounds = rect,
                            Style = s.Style
                        });
                        continue;
                    }
                }

                // If we got here: either pure curves or linear bits weren’t meaningful
                result.Add(new SimpleShape
                {
                    Kind = hasCurve ? SimpleShapeKind.Curvy : SimpleShapeKind.Polyline,
                    Page = s.Page,
                    Bounds = TightBoundsApprox(s),
                    Style = s.Style
                });
            }

            // Optional: merge collinear, overlapping lines (useful for gridlines)
            result = MergeCollinearLines(result);

            return result;
        }

        public static List<DetectedRect> ExtractDetectedRects(IEnumerable<SimpleShape> shapes)
        {
            var rects = new List<DetectedRect>();
            foreach (var s in shapes.Where(x => x.Kind == SimpleShapeKind.Rectangle))
            {
                var r = s.Bounds;
                rects.Add(new DetectedRect(
                    s.Page,
                    Left: r.Left,
                    Top: r.Top,         // Note: PDF Y-up; adapt in overlay if needed
                    Right: r.Right,
                    Bottom: r.Bottom,
                    LineWidth: s.Style?.LineWidth ?? 1f
                ));
            }
            return rects;
        }

        // ---------- helpers ----------

        private static RectangleF RectFromRectOp(PathSegment seg)
        {
            // X1,Y1 = left,bottom; X2=width, Y2=height (per our model)
            var left = seg.X1;
            var bottom = seg.Y1;
            var width = seg.X2 ?? 0f;
            var height = seg.Y2 ?? 0f;
            return new RectangleF(left, bottom, width, height);
        }

        private static List<PointF> CollectPolylinePoints(PathShape s)
        {
            var pts = new List<PointF>();
            PointF? current = null;
            PointF? moveStart = null;
            foreach (var seg in s.Segments)
            {
                switch (seg.Op)
                {
                    case PathOperation.MoveTo:
                        current = new PointF(seg.X1, seg.Y1);
                        moveStart = current;
                        pts.Add(current.Value);
                        break;
                    case PathOperation.LineTo:
                        if (current is null) current = new PointF(seg.X1, seg.Y1);
                        var next = new PointF(seg.X1, seg.Y1);
                        // avoid duplicating identical points
                        if (!ApproximatelySame(current.Value, next))
                            pts.Add(next);
                        current = next;
                        break;
                    case PathOperation.ClosePath:
                        if (moveStart.HasValue && !ApproximatelySame(pts.Last(), moveStart.Value))
                            pts.Add(moveStart.Value);
                        break;
                }
            }
            // dedupe consecutive duplicates
            for (int i = pts.Count - 2; i >= 0; i--)
                if (ApproximatelySame(pts[i], pts[i + 1])) pts.RemoveAt(i + 1);
            return pts;
        }



        private static List<PointF> CollectPolylinePointsLinearOnly(PathShape s)
        {
            var pts = new List<PointF>();
            PointF? current = null;
            PointF? moveStart = null;

            foreach (var seg in s.Segments)
            {
                switch (seg.Op)
                {
                    case PathOperation.MoveTo:
                        current = new PointF(seg.X1, seg.Y1);
                        moveStart = current;
                        pts.Add(current.Value);
                        break;
                    case PathOperation.LineTo:
                        if (current is null) current = new PointF(seg.X1, seg.Y1);
                        var next = new PointF(seg.X1, seg.Y1);
                        if (!ApproximatelySame(current.Value, next))
                            pts.Add(next);
                        current = next;
                        break;
                    case PathOperation.Rect:
                        // Translate 're' to 4 corners (left-bottom to left-top etc.)
                        var r = RectFromRectOp(seg);
                        var lb = new PointF(r.Left, r.Bottom);
                        var lt = new PointF(r.Left, r.Top);
                        var rt = new PointF(r.Right, r.Top);
                        var rb = new PointF(r.Right, r.Bottom);
                        pts.Add(lb); pts.Add(lt); pts.Add(rt); pts.Add(rb); pts.Add(lb);
                        break;
                    case PathOperation.ClosePath:
                        if (moveStart.HasValue && !ApproximatelySame(pts.Last(), moveStart.Value))
                            pts.Add(moveStart.Value);
                        break;
                        // ignore curves
                }
            }

            // dedupe consecutive duplicates
            for (int i = pts.Count - 2; i >= 0; i--)
                if (ApproximatelySame(pts[i], pts[i + 1])) pts.RemoveAt(i + 1);

            return pts;
        }

        private static (PointF A, PointF B)? EndpointsOfLongestHVRun(List<PointF> pts)
        {
            // Find the longest horizontal or vertical span from the polyline points.
            (PointF A, PointF B)? best = null;
            float bestLen = 0f;

            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var a = pts[i];
                var b = pts[i + 1];
                float dx = b.X - a.X, dy = b.Y - a.Y;

                if (!(IsHorizontal(dy) || IsVertical(dx))) continue;

                float len = Math.Abs(IsHorizontal(dy) ? dx : dy);
                if (len > bestLen)
                {
                    bestLen = len;
                    best = (a, b);
                }
            }

            return bestLen >= MinLineLen ? best : null;
        }

        private static bool IsClosedRectangle(List<PointF> pts, out RectangleF rect)
        {
            rect = RectangleF.Empty;
            if (pts.Count < 4) return false;

            // If closed path, last equals first
            bool closed = ApproximatelySame(pts.First(), pts.Last());
            var core = closed ? pts.Take(pts.Count - 1).ToList() : pts;

            if (core.Count != 4) return false; // many PDFs use exactly 4 corners for rectangles

            // Check edges axis-aligned
            for (int i = 0; i < core.Count; i++)
            {
                var a = core[i];
                var b = core[(i + 1) % core.Count];
                if (!(IsHorizontal(b.Y - a.Y) || IsVertical(b.X - a.X)))
                    return false;
            }

            rect = BoundsFromPoints(core);
            return true;
        }

        private static RectangleF BoundsFromPoints(List<PointF> pts)
        {
            float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
            foreach (var p in pts)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }
            return new RectangleF(minX, minY, maxX - minX, maxY - minY);
        }

        private static RectangleF TightBoundsApprox(PathShape s)
        {
            var pts = new List<PointF>();
            foreach (var seg in s.Segments)
            {
                switch (seg.Op)
                {
                    case PathOperation.MoveTo:
                    case PathOperation.LineTo:
                        pts.Add(new PointF(seg.X1, seg.Y1));
                        break;
                    case PathOperation.Rect:
                        var r = RectFromRectOp(seg);
                        pts.Add(new PointF(r.Left, r.Top));
                        pts.Add(new PointF(r.Right, r.Bottom));
                        break;
                    case PathOperation.CurveTo:
                        // Approximate: include control + end points (won’t be tight but OK for filtering)
                        pts.Add(new PointF(seg.X1, seg.Y1));
                        if (seg.X2.HasValue && seg.Y2.HasValue) pts.Add(new PointF(seg.X2.Value, seg.Y2.Value));
                        if (seg.X3.HasValue && seg.Y3.HasValue) pts.Add(new PointF(seg.X3.Value, seg.Y3.Value));
                        break;
                }
            }
            return pts.Count == 0 ? RectangleF.Empty : BoundsFromPoints(pts);
        }

        private static bool IsHorizontal(float dy) => Math.Abs(dy) <= OrthoTol;
        private static bool IsVertical(float dx) => Math.Abs(dx) <= OrthoTol;

        private static bool ApproximatelySame(PointF a, PointF b)
            => Math.Abs(a.X - b.X) <= CollinearMergeTol && Math.Abs(a.Y - b.Y) <= CollinearMergeTol;

        private static RectangleF NormalizeRect(float x1, float y1, float x2, float y2)
        {
            var left = Math.Min(x1, x2);
            var right = Math.Max(x1, x2);
            var bottom = Math.Min(y1, y2);
            var top = Math.Max(y1, y2);
            return new RectangleF(left, bottom, right - left, top - bottom);
        }

        private static List<SimpleShape> MergeCollinearLines(List<SimpleShape> shapes)
        {
            var lines = shapes.Where(s => s.Kind == SimpleShapeKind.Line).ToList();
            var others = shapes.Where(s => s.Kind != SimpleShapeKind.Line).ToList();

            // Very light pass: merge perfectly aligned, overlapping H or V lines on the same page
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i] == null) continue;
                var li = lines[i];

                for (int j = i + 1; j < lines.Count; j++)
                {
                    if (lines[j] == null) continue;
                    var lj = lines[j];
                    if (li.Page != lj.Page) continue;

                    var hi = IsHorizontal(li.Bounds.Height);
                    var hj = IsHorizontal(lj.Bounds.Height);
                    var vi = IsVertical(li.Bounds.Width);
                    var vj = IsVertical(lj.Bounds.Width);

                    if ((hi && hj && Math.Abs(li.Bounds.Top - lj.Bounds.Top) <= CollinearMergeTol) ||
                        (vi && vj && Math.Abs(li.Bounds.Left - lj.Bounds.Left) <= CollinearMergeTol))
                    {
                        // Merge spans
                        var merged = RectangleF.Union(li.Bounds, lj.Bounds);
                        li = new SimpleShape
                        {
                            Kind = SimpleShapeKind.Line,
                            Page = li.Page,
                            Bounds = merged,
                            Style = li.Style
                        };
                        lines[i] = li;
                        lines[j] = null!;
                    }
                }
            }

            others.AddRange(lines.Where(l => l != null));
            return others;
        }

        public static List<SimpleShape> InferRectanglesFromLinesGrid(List<SimpleShape> shapes)
        {
            const float XYTol = 1.2f;  // alignment tolerance (points)
            const float GapTol = 1.0f;  // tolerated gap when merging fragments
            const float MinEdge = 6f;   // ignore tiny edges

            var lines = shapes.Where(s => s.Kind == SimpleShapeKind.Line).ToList();
            var others = shapes.Where(s => s.Kind != SimpleShapeKind.Line).ToList();
            var resultRects = new List<SimpleShape>();

            foreach (var pageGroup in lines.GroupBy(l => l.Page))
            {
                int page = pageGroup.Key;

                // ---- collect raw spans (prefer Endpoints; fallback to Bounds) ----
                var rawH = new List<(float y, float x1, float x2, PathStyle style)>();
                var rawV = new List<(float x, float y1, float y2, PathStyle style)>();

                foreach (var l in pageGroup)
                {
                    PointF A, B;
                    if (l.Endpoints.HasValue) { A = l.Endpoints.Value.A; B = l.Endpoints.Value.B; }
                    else
                    {
                        var r = l.Bounds;
                        if (r.Width >= r.Height)
                        {
                            A = new PointF(r.Left, (r.Top + r.Bottom) * 0.5f);
                            B = new PointF(r.Right, (r.Top + r.Bottom) * 0.5f);
                        }
                        else
                        {
                            A = new PointF((r.Left + r.Right) * 0.5f, r.Bottom);
                            B = new PointF((r.Left + r.Right) * 0.5f, r.Top);
                        }
                    }

                    if (Math.Abs(A.Y - B.Y) <= XYTol)
                    {
                        var y = 0.5f * (A.Y + B.Y);
                        var x1 = Math.Min(A.X, B.X);
                        var x2 = Math.Max(A.X, B.X);
                        if (x2 - x1 >= MinEdge) rawH.Add((y, x1, x2, l.Style));
                    }
                    else if (Math.Abs(A.X - B.X) <= XYTol)
                    {
                        var x = 0.5f * (A.X + B.X);
                        var y1 = Math.Min(A.Y, B.Y);
                        var y2 = Math.Max(A.Y, B.Y);
                        if (y2 - y1 >= MinEdge) rawV.Add((x, y1, y2, l.Style));
                    }
                }

                // expand spans slightly by line width, then merge collinear overlaps
                var H = MergeH(ExpandH(rawH), GapTol);
                var V = MergeV(ExpandV(rawV), GapTol);
                if (H.Count == 0 || V.Count == 0) continue;

                // ---- build grid axes from BOTH orientations’ edges ----
                var xs = V.Select(v => v.x)
                          .Concat(H.SelectMany(h => new[] { h.x1, h.x2 }))
                          .Distinct()
                          .OrderBy(x => x)
                          .ToList();

                var ys = H.Select(h => h.y)
                          .Concat(V.SelectMany(v => new[] { v.y1, v.y2 }))
                          .Distinct()
                          .OrderBy(y => y)
                          .ToList();

                // quick buckets for coverage checks
                var HbyY = H.GroupBy(h => RoundTol(h.y, XYTol)).ToDictionary(g => g.Key, g => g.OrderBy(s => s.x1).ToList());
                var VbyX = V.GroupBy(v => RoundTol(v.x, XYTol)).ToDictionary(g => g.Key, g => g.OrderBy(s => s.y1).ToList());

                // ---- walk adjacent grid cells ----
                for (int yi = 0; yi + 1 < ys.Count; yi++)
                {
                    float yTop = ys[yi], yBot = ys[yi + 1];
                    if (yBot - yTop < MinEdge) continue;

                    if (!HbyY.TryGetValue(RoundTol(yTop, XYTol), out var topHs)) continue;
                    if (!HbyY.TryGetValue(RoundTol(yBot, XYTol), out var botHs)) continue;

                    for (int xi = 0; xi + 1 < xs.Count; xi++)
                    {
                        float xL = xs[xi], xR = xs[xi + 1];
                        if (xR - xL < MinEdge) continue;

                        // horizontals must cover [xL, xR]
                        if (!SpanListCovers(topHs, xL, xR, XYTol)) continue;
                        if (!SpanListCovers(botHs, xL, xR, XYTol)) continue;

                        // verticals at xL and xR must cover [yTop, yBot]
                        if (!VbyX.TryGetValue(RoundTol(xL, XYTol), out var vLs)) continue;
                        if (!VbyX.TryGetValue(RoundTol(xR, XYTol), out var vRs)) continue;
                        if (!SpanListCoversY(vLs, yTop, yBot, XYTol)) continue;
                        if (!SpanListCoversY(vRs, yTop, yBot, XYTol)) continue;

                        // rectangle cell found
                        var r = NormalizeRect(xL, yTop, xR, yBot);
                        resultRects.Add(new SimpleShape
                        {
                            Kind = SimpleShapeKind.Rectangle,
                            Page = page,
                            Bounds = r,
                            Style = topHs.First().style // nominal
                        });
                    }
                }
            }

            // keep originals + add rects
            others.AddRange(lines);
            others.AddRange(resultRects);
            return others;

            // --------- helpers (local to the method) ---------
            static float RoundTol(float v, float tol) => (float)Math.Round(v / tol) * tol;

            static List<(float y, float x1, float x2, PathStyle style)> ExpandH(
                List<(float y, float x1, float x2, PathStyle style)> hs)
            {
                var r = new List<(float y, float x1, float x2, PathStyle style)>(hs.Count);
                foreach (var h in hs)
                {
                    float pad = (h.style?.LineWidth ?? 1f) * 0.75f;
                    r.Add((h.y, h.x1 - pad, h.x2 + pad, h.style));
                }
                return r;
            }

            static List<(float x, float y1, float y2, PathStyle style)> ExpandV(
                List<(float x, float y1, float y2, PathStyle style)> vs)
            {
                var r = new List<(float x, float y1, float y2, PathStyle style)>(vs.Count);
                foreach (var v in vs)
                {
                    float pad = (v.style?.LineWidth ?? 1f) * 0.75f;
                    r.Add((v.x, v.y1 - pad, v.y2 + pad, v.style));
                }
                return r;
            }

            static bool SpanListCovers(List<(float y, float x1, float x2, PathStyle style)> spans, float xL, float xR, float tol)
            {
                float cur = xL - tol;
                foreach (var s in spans)
                {
                    if (s.x2 < cur - tol) continue;
                    if (s.x1 > xR - tol) break;
                    if (s.x1 <= cur + tol) cur = Math.Max(cur, s.x2);
                    if (cur >= xR - tol) return true;
                }
                return cur >= xR - tol;
            }

            static bool SpanListCoversY(List<(float x, float y1, float y2, PathStyle style)> spans, float yTop, float yBot, float tol)
            {
                float cur = yTop - tol;
                foreach (var s in spans)
                {
                    if (s.y2 < cur - tol) continue;
                    if (s.y1 > yBot - tol) break;
                    if (s.y1 <= cur + tol) cur = Math.Max(cur, s.y2);
                    if (cur >= yBot - tol) return true;
                }
                return cur >= yBot - tol;
            }

            static List<(float y, float x1, float x2, PathStyle style)> MergeH(
                List<(float y, float x1, float x2, PathStyle style)> hs, float gap)
            {
                var res = new List<(float y, float x1, float x2, PathStyle style)>();
                if (hs.Count == 0) return res;

                hs = hs.OrderBy(h => h.y).ThenBy(h => h.x1).ToList();
                int i = 0;
                while (i < hs.Count)
                {
                    float y = hs[i].y;
                    var bucket = new List<(float y, float x1, float x2, PathStyle style)>();
                    while (i < hs.Count && Math.Abs(hs[i].y - y) <= 0.5f) { bucket.Add(hs[i]); i++; }

                    bucket = bucket.OrderBy(b => b.x1).ToList();
                    float x1 = bucket[0].x1, x2 = bucket[0].x2;
                    var style = bucket[0].style;
                    for (int k = 1; k < bucket.Count; k++)
                    {
                        var b = bucket[k];
                        if (b.x1 <= x2 + gap) x2 = Math.Max(x2, b.x2);
                        else { res.Add((y, x1, x2, style)); x1 = b.x1; x2 = b.x2; style = b.style; }
                    }
                    res.Add((y, x1, x2, style));
                }
                return res;
            }

            static List<(float x, float y1, float y2, PathStyle style)> MergeV(
                List<(float x, float y1, float y2, PathStyle style)> vs, float gap)
            {
                var res = new List<(float x, float y1, float y2, PathStyle style)>();
                if (vs.Count == 0) return res;

                vs = vs.OrderBy(v => v.x).ThenBy(v => v.y1).ToList();
                int i = 0;
                while (i < vs.Count)
                {
                    float x = vs[i].x;
                    var bucket = new List<(float x, float y1, float y2, PathStyle style)>();
                    while (i < vs.Count && Math.Abs(vs[i].x - x) <= 0.5f) { bucket.Add(vs[i]); i++; }

                    bucket = bucket.OrderBy(b => b.y1).ToList();
                    float y1 = bucket[0].y1, y2 = bucket[0].y2;
                    var style = bucket[0].style;
                    for (int k = 1; k < bucket.Count; k++)
                    {
                        var b = bucket[k];
                        if (b.y1 <= y2 + gap) y2 = Math.Max(y2, b.y2);
                        else { res.Add((x, y1, y2, style)); y1 = b.y1; y2 = b.y2; style = b.style; }
                    }
                    res.Add((x, y1, y2, style));
                }
                return res;
            }

            static RectangleF NormalizeRect(float x1, float y1, float x2, float y2)
            {
                var left = Math.Min(x1, x2);
                var right = Math.Max(x1, x2);
                var bottom = Math.Min(y1, y2);
                var top = Math.Max(y1, y2);
                return new RectangleF(left, bottom, right - left, top - bottom);
            }
        }

    }
}
