using PdfInspector.Domain.Model;
using SimpleBase;
using System.Text;
using Decoder = SevenZip.Compression.LZMA.Decoder;

namespace PdfInspector.Core.Extraction
{
    public static class BarcodeDecoder
    {
        private static readonly string[] sourceArray = [ "SID", "Version", "ID", "DD", "AM", "MSG", "ON", "VS",
                         "VII", "INI", "VIR", "INR", "DUZP", "DPPD", "DT",
                         "TB0", "T0", "CC", "X-SW" ];

        public static DecodedBarcode ParseQrCodeData(string qrText)
        {
            DecodedBarcode barcodeFound;
            // --- 1. Check for QR Faktura (Czech) ---
            if (qrText.StartsWith("SID*"))
            {
                QrFakturaData fakturaData = DecodeQrFaktura(qrText) with { Format = "QrFaktura (CZ)" };
                barcodeFound = new DecodedBarcode
                {
                    BarcodeType = "QrFaktura",
                    CapturedText = qrText,
                    Decoded = fakturaData
                };
                //Console.WriteLine($"Successfully decoded QR Faktura. Invoice ID: {fakturaData.ID}");
            }
            // --- 2. Check for "bysquare" (Slovak) ---
            else if (qrText.StartsWith("000"))
            {
                try
                {
                    //var decoder = new PayBySquareDecoder();
                    PayBySquareData payData = DecodePayBySquare(qrText) with { Format = "PayBySquare (SK)" };
                    barcodeFound = new DecodedBarcode
                    {
                        BarcodeType = "PayBySquare",
                        CapturedText = qrText,
                        Decoded = payData
                    };
                    //Console.WriteLine($"Successfully decoded bysquare. IBAN: {payData.IBAN}");
                }
                catch (Exception ex)
                {
                    //Console.WriteLine($"Failed to decode bysquare string: {ex.Message}");
                    barcodeFound = new DecodedBarcode { BarcodeType = "PayBySquare (Error)", CapturedText = qrText, Decoded = null };
                }
            }
            // --- 3. Check for UPN QR (Slovenian) ---
            else if (qrText.StartsWith("UPNQR"))
            {
                //var decoder = new QrDecoder();
                UpnQrData upnData = DecodeUpn(qrText) with { Format = "UpnQr (SI)" };
                barcodeFound = new DecodedBarcode
                {
                    BarcodeType = "UpnQr",
                    CapturedText = qrText,
                    Decoded = upnData
                };
                //Console.WriteLine($"Successfully decoded UPN QR. Payee: {upnData.PayeeName}");
            }
            // --- 4. Fallback (Unknown) ---
            else
            {
                barcodeFound = new DecodedBarcode
                {
                    BarcodeType = "Unknown",
                    CapturedText = qrText,
                    Decoded = null
                };
                //Console.WriteLine("QR code scanned, but format is not recognized.");
            }
            return barcodeFound;
        }

        private static QrFakturaData DecodeQrFaktura(string qrText)
        {
            Dictionary<string, string> data = [];
            string[] parts = qrText.Split('*');

            // The first two parts are positional (SID and Version)
            if (parts.Length > 0) data["SID"] = parts[0];
            if (parts.Length > 1) data["Version"] = parts[1];

            // The rest are key-value pairs
            for (int i = 2; i < parts.Length; i++)
            {
                // Split on the first colon only
                string[] kvp = parts[i].Split([':'], 2);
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
                    !sourceArray.Contains(kvp.Key))
                    .ToDictionary(kvp => kvp.Key, kvp => kvp.Value)
            };
        }

        /// <summary>
        /// Decodes a raw PAY by Square string into a structured data record.
        /// </summary>
        /// <param name="qrCodeString">The raw string from the QR code scanner.</param>
        /// <returns>A PayBySquareData record with the decoded fields.</returns>
        /// <exception cref="Exception">Throws an exception if decoding or parsing fails.</exception>
        private static PayBySquareData DecodePayBySquare(string qrCodeString)
        {
            // 1. Decode the Base32 (Extended Hex) string to bytes
            byte[] compressedData = Base32.ExtendedHex.Decode(qrCodeString);

            // 2. Hardcode the LZMA properties (1 byte prop + 4 bytes dict size)
            // This is based on the official TypeScript implementation.
            byte[] properties = [0x5D, 0x00, 0x00, 0x20, 0x00];

            // 3. Get the uncompressed size (16-bit ushort at index 2)
            long outSize = BitConverter.ToUInt16(compressedData, 2);

            // 4. Create the decoder
            Decoder decoder = new();
            decoder.SetDecoderProperties(properties);

            // 5. Decompress the data
            byte[] decompressedData;

            // The actual payload starts at byte 4
            int payloadOffset = 4;
            using (MemoryStream inStream = new(compressedData, payloadOffset, compressedData.Length - payloadOffset))
            using (MemoryStream outStream = new())
            {
                long compressedSize = inStream.Length;
                decoder.Code(inStream, outStream, compressedSize, outSize, null);
                decompressedData = outStream.ToArray();
            }

            // 6. Skip 4-byte CRC32 checksum
            int crc32Size = 4;
            if (decompressedData.Length <= crc32Size)
            {
                throw new Exception("Decompressed data is too short, missing CRC32.");
            }

            // 7. Convert the rest of the payload to a string
            string tsvData = Encoding.UTF8.GetString(decompressedData, crc32Size, decompressedData.Length - crc32Size);

            // 8. Parse the TSV string and return the record
            return ParseTsvData(tsvData);
        }

        /// <summary>
        /// Parses the tab-separated string into a PayBySquareData record.
        /// </summary>
        private static PayBySquareData ParseTsvData(string tsv)
        {
            string[] fields = tsv.Split('\t');
            //Dictionary<string, string> data = [];

            // Map fields based on the common structure.
            // A more robust parser would check 'NumberOfPayments' and 'NumberOfAccounts'
            // and loop through them, but for typical single-payment invoices, this is stable.
            try
            {
                return new PayBySquareData
                {
                    InvoiceID = fields.Length > 0 ? fields[0] : null,
                    NumberOfPayments = fields.Length > 1 ? fields[1] : null,
                    PaymentType = fields.Length > 2 ? fields[2] : null,
                    Amount = fields.Length > 3 ? fields[3] : null,
                    CurrencyCode = fields.Length > 4 ? fields[4] : null,
                    DueDate = fields.Length > 5 ? fields[5] : null,
                    VariableSymbol = fields.Length > 6 ? fields[6] : null,
                    ConstantSymbol = fields.Length > 7 ? fields[7] : null,
                    SpecificSymbol = fields.Length > 8 ? fields[8] : null,
                    // fields[9] is Originator's Reference Info
                    PaymentNote = fields.Length > 10 ? fields[10] : null,
                    NumberOfAccounts = fields.Length > 11 ? fields[11] : null,
                    IBAN = fields.Length > 12 ? fields[12] : null,
                    BIC = fields.Length > 13 ? fields[13] : null
                };
            }
            catch (Exception ex)
            {
                throw new Exception($"Failed to parse TSV data. Content: {tsv}", ex);
            }
        }

        private static UpnQrData DecodeUpn(string qrText)
        {
            try
            {
                string[] lines = qrText.Split(['\n'], StringSplitOptions.None);

                // Helper to safely get a line
                string? GetLine(int index) => lines.Length > index ? lines[index] : null;

                return new UpnQrData
                {
                    // Based on the fixed-line format you provided
                    PayerName = GetLine(5),
                    PayerAddress = GetLine(6),
                    PayerCity = GetLine(7),
                    Amount = GetLine(8),
                    Purpose = GetLine(11),
                    DueDate = GetLine(12),
                    PayeeIBAN = GetLine(13),
                    PayeeReference = GetLine(14),
                    PayeeName = GetLine(15),
                    PayeeAddress = GetLine(16),
                    PayeeCity = GetLine(17)
                };
            }
            catch (Exception)
            {
                // Handle or log the parsing error
                return new UpnQrData(); // Return empty object
            }
        }
    }
}
