using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using PdfInspector.Domain.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PdfInspector.Core.Parsing
{

    public class TextCaptureListener : IEventListener
    {
        private readonly List<TextSpan> _out;

        public TextCaptureListener(List<TextSpan> sink) => _out = sink;

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_TEXT)
            {
                return;
            }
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
