using PdfInspector.Domain.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SevenZip.Compression.LZMA;
using SimpleBase;
using System.IO;
using Decoder = SevenZip.Compression.LZMA.Decoder;

namespace PdfInspector.Core.Extraction
{

    /// <summary>
    /// Decodes PAY by Square QR code strings.
    /// </summary>
    public class PayBySquareDecoder
    {
        /// <summary>
        /// Decodes a raw PAY by Square string into a structured data record.
        /// </summary>
        /// <param name="qrCodeString">The raw string from the QR code scanner.</param>
        /// <returns>A PayBySquareData record with the decoded fields.</returns>
        /// <exception cref="Exception">Throws an exception if decoding or parsing fails.</exception>
        public PayBySquareData Decode(string qrCodeString)
        {
            // 1. Decode the Base32 (Extended Hex) string to bytes
            byte[] compressedData = Base32.ExtendedHex.Decode(qrCodeString);

            // 2. Hardcode the LZMA properties (1 byte prop + 4 bytes dict size)
            // This is based on the official TypeScript implementation.
            byte[] properties = new byte[] { 0x5D, 0x00, 0x00, 0x20, 0x00 };

            // 3. Get the uncompressed size (16-bit ushort at index 2)
            long outSize = BitConverter.ToUInt16(compressedData, 2);

            // 4. Create the decoder
            Decoder decoder = new Decoder();
            decoder.SetDecoderProperties(properties);

            // 5. Decompress the data
            byte[] decompressedData;

            // The actual payload starts at byte 4
            int payloadOffset = 4;
            using (var inStream = new MemoryStream(compressedData, payloadOffset, compressedData.Length - payloadOffset))
            using (var outStream = new MemoryStream())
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
        private PayBySquareData ParseTsvData(string tsv)
        {
            string[] fields = tsv.Split('\t');
            var data = new Dictionary<string, string>();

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
    }
}
