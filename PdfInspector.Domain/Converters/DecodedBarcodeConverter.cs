using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PdfInspector.Domain.Model;

namespace PdfInspector.Domain.Converters
{
    public class DecodedBarcodeConverter : JsonConverter<DecodedBarcode>
    {
        public override DecodedBarcode? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            // 1. Parse the JSON object safely
            using JsonDocument doc = JsonDocument.ParseValue(ref reader);
            JsonElement root = doc.RootElement;

            // 2. Read the required properties
            // (Note: JSON property names are lowercase based on your serializer settings)
            string barcodeType = root.GetProperty("barcodetype").GetString() ?? "Unknown";
            string capturedText = root.GetProperty("capturedText").GetString() ?? "";

            // 3. Polymorphic Deserialization of 'decoded'
            object? decodedObject = null;
            if (root.TryGetProperty("decoded", out JsonElement decodedElement) && decodedElement.ValueKind != JsonValueKind.Null)
            {
                // Based on the type string, deserialize to the specific Record
                decodedObject = barcodeType switch
                {
                    "PayBySquare" => JsonSerializer.Deserialize(decodedElement.GetRawText(), typeof(PayBySquareData), options),
                    "QrFaktura" => JsonSerializer.Deserialize(decodedElement.GetRawText(), typeof(QrFakturaData), options),
                    "UpnQr" => JsonSerializer.Deserialize(decodedElement.GetRawText(), typeof(UpnQrData), options),
                    _ => null // Unknown type, leave as null or JsonElement
                };
            }

            // 4. Reconstruct the record
            return new DecodedBarcode
            {
                BarcodeType = barcodeType,
                CapturedText = capturedText,
                Decoded = decodedObject
            };
        }

        public override void Write(Utf8JsonWriter writer, DecodedBarcode value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();

            writer.WriteString("barcodetype", value.BarcodeType);
            writer.WriteString("capturedText", value.CapturedText);

            writer.WritePropertyName("decoded");
            if (value.Decoded != null)
            {
                // Serialize the specific runtime type (PayBySquareData, etc.)
                JsonSerializer.Serialize(writer, value.Decoded, value.Decoded.GetType(), options);
            }
            else
            {
                writer.WriteNullValue();
            }

            writer.WriteEndObject();
        }
    }
}