using PdfInspector.WinForms;
using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;

namespace PdfInspector.Domain
{
    public class ParentSelectorConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext context) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext context) => true;

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
        {
            if (context?.Instance is not RectEntity current) 
                return new(new string[0]);

            var tpl = TemplateModel.Current;
            if (tpl is null) return new(new string[0]);

            // look on the same page
            var pageList = tpl.ForPage(current.PageNumber);

            var options = pageList
                .Where(r => r.Type is RectType.Section or RectType.Table)
                .Where(c => c.Contains(current))    // Option 1: only surrounding containers
                .Select(c => c.Name)
                .Distinct()
                .OrderBy(n => n)
                .ToList();

            if (options.Count == 0)
                options.Add("(none)");

            return new StandardValuesCollection(options);
        }

        public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
        {
            if (context?.Instance is not RectEntity current) 
                return base.ConvertFrom(context, culture, value);

            var tpl = TemplateModel.Current;
            if (tpl is null) 
                return base.ConvertFrom(context, culture, value);

            string? name = value?.ToString();
            if (string.IsNullOrWhiteSpace(name) || name == "(none)")
            {
                current.ParentId = null;
                current.ParentName = null;
                return "(none)";
            }

            var parent = tpl.ForPage(current.PageNumber)
                            .FirstOrDefault(p => p.Name == name && (p.Type is RectType.Section or RectType.Table));
            if (parent != null)
            {
                current.ParentId = parent.Id;
                current.ParentName = parent.Name;
                return parent.Name;
            }

            return base.ConvertFrom(context, culture, value);
        }
    }
}
