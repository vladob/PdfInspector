using PdfInspector.Domain.Model;
using System.ComponentModel;
using System.Globalization;

namespace PdfInspector.Domain
{
    public class ParentSelectorConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => true;

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        {
            if (context?.Instance is not Element current) 
                return new(Array.Empty<string>());

            PdfTemplate? tpl = current.OwnerTemplate;
            if (tpl is null) return new(Array.Empty<string>());

            // look on the same page
            List<Element> pageList = tpl.ForPage(current.PageNumber);

            List<string> options = [.. pageList
                .Where(r => r.Type is ElementType.Section or ElementType.Table)
                .Where(c => c.Contains(current))    // Option 1: only surrounding containers
                .Select(c => c.Name)
                .Distinct()
                .OrderBy(n => n)];

            if (options.Count == 0)
                options.Add("(none)");

            return new StandardValuesCollection(options);
        }

        public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        {
            if (context?.Instance is not Element current) 
                return base.ConvertFrom(context, culture, value);

            PdfTemplate? tpl = current.OwnerTemplate;
            if (tpl is null) 
                return base.ConvertFrom(context, culture, value);

            string? name = value?.ToString();
            if (string.IsNullOrWhiteSpace(name) || name == "(none)")
            {
                current.ParentId = null;
                current.ParentName = null;
                return "(none)";
            }

            Element? parent = tpl.ForPage(current.PageNumber)
                            .FirstOrDefault(p => p.Name == name && (p.Type is ElementType.Section or ElementType.Table));
            if (parent != null)
            {
                current.ParentId = parent.Id;
                current.ParentName = parent.Name;
                return parent.Name;
            }

            if (value == null)
                return null;
            else
                return base.ConvertFrom(context, culture, value);
        }
    }
}
