using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using PdfInspector.Core.Model;
using PdfInspector.Core.Parsing;
using PdfInspector.Domain;
using System.Collections.Generic;

namespace PdfInspector.Core.Extraction
{
    /// <summary>
    /// iText7-based extractor (9.x-friendly). Text via RENDER_TEXT.
    /// Vector rectangles will be derived from path shapes using your PathCaptureListener.
    /// </summary>
    public sealed class IText7Extractor : IPdfGeometryExtractor
    {
        /// <summary>
        /// Capture vector paths (stroke/fill) with PathCaptureListener.
        /// Coordinates are in PDF points, page space.
        /// </summary>
        public static List<PathShape> GetPaths(string pdfPath, int? page = null)
        {
            var shapes = new List<PathShape>();

            using var reader = new PdfReader(pdfPath);
            using var pdf = new PdfDocument(reader);

            

            if (page.HasValue)
            {
                int p = page.Value; // 1-based
                var listener = new PathCaptureListener();
                var proc = new PdfCanvasProcessor(listener);
                proc.ProcessPageContent(pdf.GetPage(p));

                shapes.AddRange(listener.Shapes);
            }
            else
            {
                int total = pdf.GetNumberOfPages();
                for (int p = 1; p <= total; p++)
                {
                    var listener = new PathCaptureListener();
                    var proc = new PdfCanvasProcessor(listener);
                    proc.ProcessPageContent(pdf.GetPage(p));
                    shapes.AddRange(listener.Shapes);
                }
            }

            // Make sure the Page number is set (if your listener didn’t already do it)
            for (int i = 0; i < shapes.Count; i++)
            {
                if (shapes[i].Page == 0)
                {
                    // If you need to tag page numbers, you can do so in the listener itself.
                    // Left here as a reminder: set Page inside PathCaptureListener during capture.
                }
            }

            return shapes;
        }
        


        public IReadOnlyList<TextSpan> GetTextSpans(string pdfPath, int? page = null)
        {
            var result = new List<TextSpan>();

            using var pdf = new PdfDocument(new PdfReader(pdfPath));
            var processor = new PdfCanvasProcessor(new TextListener(result));

            if (page is int one)
            {
                processor.ProcessPageContent(pdf.GetPage(one));
            }
            else
            {
                for (int p = 1; p <= pdf.GetNumberOfPages(); p++)
                    processor.ProcessPageContent(pdf.GetPage(p));
            }

            return result;
        }

        public IReadOnlyList<VectorRect> GetRectangles(string pdfPath, int? page = null)
        {
            // Use your existing path pipeline to collect shapes.
            var shapes = PdfPathExtractor.Extract(pdfPath);

            // TODO: when you implement DetectRectangles, map to VectorRect here:
            // var rects = PdfPathExtractor.DetectRectangles(shapes)
            //     .Select(r => new VectorRect(r.Left, r.Bottom, r.Right, r.Top, r.Filled, r.Stroked, r.Page))
            //     .ToList();

            return new List<VectorRect>(); // placeholder until detection is implemented
        }

        // ---------------- internal listener for text ----------------

        private sealed class TextListener : IEventListener
        {
            private readonly List<TextSpan> _out;

            public TextListener(List<TextSpan> sink) => _out = sink;

            public void EventOccurred(IEventData data, EventType type)
            {
                if (type != EventType.RENDER_TEXT) return;

                var tri = (TextRenderInfo)data;

                var asc = tri.GetAscentLine().GetBoundingRectangle();
                var desc = tri.GetDescentLine().GetBoundingRectangle();

                float left = (float)System.Math.Min(asc.GetX(), desc.GetX());
                float bottom = (float)System.Math.Min(asc.GetY(), desc.GetY());
                float right = (float)System.Math.Max(asc.GetRight(), desc.GetRight());
                float top = (float)System.Math.Max(asc.GetTop(), desc.GetTop());

                // Note: iText7 doesn't expose page number here; your PathCaptureListener
                // tracks page externally. If you need page per span, process per page and pass it in.
                // For now we set Page = 0 to mean "unknown / current".
                _out.Add(new TextSpan(tri.GetText(), left, bottom, right, top, 0));
            }

            public ICollection<EventType> GetSupportedEvents() => new[] { EventType.RENDER_TEXT };
        }
    }
}
