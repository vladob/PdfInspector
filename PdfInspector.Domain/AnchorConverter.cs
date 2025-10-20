using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System.ComponentModel;

namespace PdfInspector.Domain;

public class AnchorConverter : StringConverter
{
    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => false; // allow free text too

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
    {
        var items = AnchorCatalog.Resolve().Select(a => a.Id).ToList(); // show Ids; or map to names if you prefer
        return new StandardValuesCollection(items);
    }

    // Optional: display Name but store Id
    public override bool CanConvertFrom(ITypeDescriptorContext? ctx, Type t) => t == typeof(string) || base.CanConvertFrom(ctx, t);

    public override object? ConvertFrom(ITypeDescriptorContext? ctx, System.Globalization.CultureInfo? culture, object value)
        => value?.ToString();

    public override object? ConvertTo(ITypeDescriptorContext? ctx, System.Globalization.CultureInfo? culture, object? value, Type destType)
    {
        if (destType == typeof(string))
        {
            var id = value?.ToString() ?? string.Empty;
            var match = AnchorCatalog.Resolve().FirstOrDefault(a => a.Id == id);
            return string.IsNullOrEmpty(match.Name) ? id : $"{match.Name} ({id})";
        }
        return base.ConvertTo(ctx, culture, value, destType);
    }
}
