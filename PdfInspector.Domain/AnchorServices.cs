using PdfInspector.Domain.Model;
using System.ComponentModel;
using System.Globalization;

namespace PdfInspector.Domain
{
    public static class AnchorServices
    {
        // MainForm should set this once:
        // AnchorServices.GetCurrentPageItems = () => _overlay.GetAllOnCurrentPage();
        private static Func<IEnumerable<Element>>? getCurrentPageItems;

        public static Func<IEnumerable<Element>>? GetCurrentPageItems { get => getCurrentPageItems; set => getCurrentPageItems = value; }
    }

    public sealed class AnchorConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => true; // dropdown only

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        {
            Element? owner = (context?.Instance as ElementProps)?.Owner;
            IEnumerable<Element> items = AnchorServices.GetCurrentPageItems?.Invoke() ?? [];
            string? containerId = owner?.ParentId;

            // The PropertyGrid expects values of the same type as the property: string (IDs).
            // First entry is null => "(none)" via ConvertTo below.
            List<string?> ids = [.. items
                .Where(x => x.ParentId == containerId && x.Id != owner?.Id) // same container, not self
                .OrderBy(x => x.Name)
                .Select(x => x.Id)
                .Prepend((string?)null)];

            return new StandardValuesCollection(ids);
        }

        public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
            => destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

        // Convert a stored ID (or null) to a friendly label for display
        public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
        {
            if (destinationType == typeof(string))
            {
                string? id = value as string;
                if (string.IsNullOrEmpty(id)) return "(none)";

                IEnumerable<Element> items = AnchorServices.GetCurrentPageItems?.Invoke() ?? [];
                Element? match = items.FirstOrDefault(x => x.Id == id);
                return match != null ? $"{match.Type}: {match.Name}" : "(none)";
            }
            return base.ConvertTo(context, culture, value, destinationType);
        }

        // Allow typing either a label or an ID; most users will pick from the dropdown.
        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
            => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

        public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        {
            string? s = value as string;
            if (string.IsNullOrWhiteSpace(s) || s == "(none)") return null;

            IEnumerable<Element> items = AnchorServices.GetCurrentPageItems?.Invoke() ?? [];
            // exact id match?
            if (items.Any(x => x.Id == s)) return s;

            // label match? (“Type: Name”)
            Element? match = items.FirstOrDefault(x => $"{x.Type}: {x.Name}".Equals(s, StringComparison.OrdinalIgnoreCase));
            return match?.Id ?? s;
        }
    }
}