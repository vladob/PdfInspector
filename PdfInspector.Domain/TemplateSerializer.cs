using Microsoft.VisualBasic.FileIO;
using PdfInspector.Domain.Model;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PdfInspector.Domain
{
    [JsonSourceGenerationOptions(
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // FIX 1: Use the correct Enum for source generation
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase
    )]
    [JsonSerializable(typeof(PdfTemplate))]
    [JsonSerializable(typeof(TemplatePage))]
    [JsonSerializable(typeof(Element))]
    [JsonSerializable(typeof(ElementType))]
    [JsonSerializable(typeof(ExtractionType))]
    [JsonSerializable(typeof(FieldType))]
    [JsonSerializable(typeof(TemplateType))]
    // FIX 2: Changed InspectorBarcode to Barcode to match your Models.cs
    [JsonSerializable(typeof(DecodedBarcode))]
    [JsonSerializable(typeof(QrFakturaData))]
    [JsonSerializable(typeof(PayBySquareData))]
    [JsonSerializable(typeof(UpnQrData))]
    [JsonSerializable(typeof(ElementProps))]
    [JsonSerializable(typeof(IDictionary<string, string>))]
    internal partial class TemplateJsonContext : JsonSerializerContext
    {
    }

    public static class TemplateSerializer
    {
        // ----- SAVE -----
        public static string ToPreferredJson(PdfTemplate model)
        {
            // Once the code compiles, 'Default' will be generated automatically
            return JsonSerializer.Serialize(model, TemplateJsonContext.Default.PdfTemplate);
        }

        // ----- LOAD -----
        public static PdfTemplate FromPreferredJson(string json)
        {
            PdfTemplate template = JsonSerializer.Deserialize(json, TemplateJsonContext.Default.PdfTemplate)
                           ?? new PdfTemplate();

            RestoreOwnerLinks(template);

            return template;
        }

        public static PdfTemplate LoadAuto(string json)
        {
            return FromPreferredJson(json);
        }

        // --- Helper to restore the parent/owner links ---
        private static void RestoreOwnerLinks(PdfTemplate template)
        {
            // FIX 3: Iterate over '.Values' because Pages is a Dictionary
            foreach (TemplatePage page in template.Pages.Values)
            {
                page.OwnerTemplate = template;

                foreach (Element element in page.Elements)
                {
                    SetElementOwner(element, template, page.Page);
                }
            }
        }

        private static void SetElementOwner(Element element, PdfTemplate owner, int pageNumber)
        {
            element.OwnerTemplate = owner;
            element.PageNumber = pageNumber;

            foreach (Element child in element.Children)
            {
                SetElementOwner(child, owner, pageNumber);
            }
        }
    }
}