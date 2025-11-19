using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using System.Collections.Generic;
using System.Linq; // Needed for Contains

namespace PdfInspector.Core.Parsing
{
    public class CompositeEventListener : IEventListener
    {
        private readonly List<IEventListener> _listeners = [];

        public void AddListener(IEventListener listener)
        {
            _listeners.Add(listener);
        }

        public void EventOccurred(IEventData data, EventType type)
        {
            // Forward the event to every listener that supports it
            foreach (IEventListener listener in _listeners)
            {
                if (listener.GetSupportedEvents().Contains(type))
                {
                    listener.EventOccurred(data, type);
                }
            }
        }

        public ICollection<EventType> GetSupportedEvents()
        {
            // Return the union of all supported events
            HashSet<EventType> allEvents = [];
            foreach (IEventListener listener in _listeners)
            {
                foreach (EventType evt in listener.GetSupportedEvents())
                {
                    allEvents.Add(evt);
                }
            }
            return allEvents;
        }
    }
}