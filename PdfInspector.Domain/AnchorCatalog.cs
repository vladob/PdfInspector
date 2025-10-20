using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PdfInspector.Domain;

public static class AnchorCatalog
{
    // UI must set this to provide the available anchors (Id, Name)
    public static Func<IEnumerable<(string Id, string Name)>> Resolve
        = () => Enumerable.Empty<(string, string)>();
}
