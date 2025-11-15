using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using PdfInspector.Domain.Model;

namespace PdfInspector.Core.Extraction
{


    /// <summary>
    /// Decodes a Czech QR Faktura (SID*) string.
    /// </summary>
    public class QrFakturaDecoder
    {
        public QrFakturaData Decode(string qrText)
        {
            var data = new Dictionary<string, string>();
            string[] parts = qrText.Split('*');

            // The first two parts are positional (SID and Version)
            if (parts.Length > 0) data["SID"] = parts[0];
            if (parts.Length > 1) data["Version"] = parts[1];

            // The rest are key-value pairs
            for (int i = 2; i < parts.Length; i++)
            {
                // Split on the first colon only
                string[] kvp = parts[i].Split(new[] { ':' }, 2);
                if (kvp.Length == 2)
                {
                    data[kvp[0]] = kvp[1];
                }
            }

            // Map the dictionary to the strongly-typed record
            return new QrFakturaData
            {
                SID = data.GetValueOrDefault("SID"),
                Version = data.GetValueOrDefault("Version"),
                ID = data.GetValueOrDefault("ID"),
                DD = data.GetValueOrDefault("DD"),
                AM = data.GetValueOrDefault("AM"),
                MSG = data.GetValueOrDefault("MSG"),
                ON = data.GetValueOrDefault("ON"),
                VS = data.GetValueOrDefault("VS"),
                VII = data.GetValueOrDefault("VII"),
                INI = data.GetValueOrDefault("INI"),
                VIR = data.GetValueOrDefault("VIR"),
                INR = data.GetValueOrDefault("INR"),
                DUZP = data.GetValueOrDefault("DUZP"),
                DPPD = data.GetValueOrDefault("DPPD"),
                DT = data.GetValueOrDefault("DT"),
                TB0 = data.GetValueOrDefault("TB0"),
                T0 = data.GetValueOrDefault("T0"),
                CC = data.GetValueOrDefault("CC"),
                XSW = data.GetValueOrDefault("X-SW"),

                // Store any extra fields just in case
                ExtraFields = data.Where(kvp =>
                    !new[] { "SID", "Version", "ID", "DD", "AM", "MSG", "ON", "VS",
                         "VII", "INI", "VIR", "INR", "DUZP", "DPPD", "DT",
                         "TB0", "T0", "CC", "X-SW" }.Contains(kvp.Key))
                    .ToDictionary(kvp => kvp.Key, kvp => kvp.Value)
            };
        }
    }

    // Helper extension to make the mapping cleaner
    internal static class DictionaryExtensions
    {
        public static string? GetValueOrDefault(this Dictionary<string, string> dict, string key)
        {
            return dict.TryGetValue(key, out var value) ? value : null;
        }
    }
}
