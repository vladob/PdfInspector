using PdfInspector.Domain.Model;
using System.ComponentModel;
using System.Globalization;

namespace PdfInspector.Domain
{
    public static class AnchorServices
    {
        // MainForm should set this once:
        // AnchorServices.GetCurrentPageItems = () => _overlay.GetAllOnCurrentPage();
        public static Func<IEnumerable<RectEntity>>? GetCurrentPageItems;
    }

    public sealed class AnchorConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext context) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext context) => true; // dropdown only

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
        {
            var owner = (context?.Instance as RectProps)?.Owner;
            var items = AnchorServices.GetCurrentPageItems?.Invoke() ?? Enumerable.Empty<RectEntity>();
            var containerId = owner?.ParentId;

            // The PropertyGrid expects values of the same type as the property: string (IDs).
            // First entry is null => "(none)" via ConvertTo below.
            var ids = items
                .Where(x => x.ParentId == containerId && x.Id != owner?.Id) // same container, not self
                .OrderBy(x => x.Name)
                .Select(x => x.Id)
                .Prepend((string?)null)
                .ToList();

            return new StandardValuesCollection(ids);
        }

        public override bool CanConvertTo(ITypeDescriptorContext context, Type destinationType)
            => destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

        // Convert a stored ID (or null) to a friendly label for display
        public override object? ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
        {
            if (destinationType == typeof(string))
            {
                var id = value as string;
                if (string.IsNullOrEmpty(id)) return "(none)";

                var items = AnchorServices.GetCurrentPageItems?.Invoke() ?? Enumerable.Empty<RectEntity>();
                var match = items.FirstOrDefault(x => x.Id == id);
                return match != null ? $"{match.Type}: {match.Name}" : "(none)";
            }
            return base.ConvertTo(context, culture, value, destinationType);
        }

        // Allow typing either a label or an ID; most users will pick from the dropdown.
        public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType)
            => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

        public override object? ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
        {
            var s = value as string;
            if (string.IsNullOrWhiteSpace(s) || s == "(none)") return null;

            var items = AnchorServices.GetCurrentPageItems?.Invoke() ?? Enumerable.Empty<RectEntity>();
            // exact id match?
            if (items.Any(x => x.Id == s)) return s;

            // label match? (“Type: Name”)
            var match = items.FirstOrDefault(x => $"{x.Type}: {x.Name}".Equals(s, StringComparison.OrdinalIgnoreCase));
            return match?.Id ?? s;
        }
    }
}