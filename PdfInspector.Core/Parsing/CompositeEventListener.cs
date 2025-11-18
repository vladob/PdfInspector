using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;

namespace PdfInspector.Core.Parsing
{
    public class CompositeEventListener : IEventListener
    {
        private readonly List<IEventListener> _listeners = new List<IEventListener>();

        public void AddListener(IEventListener listener)
        {
            _listeners.Add(listener);
        }

        public void EventOccurred(IEventData data, EventType type)
        {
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
            HashSet<EventType> allEvents = new HashSet<EventType>();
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