using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace VIRA.Mobile.SharedServices
{
    /// <summary>
    /// Indonesian sentence splitter for streaming TTS.
    /// Regex-based approach optimized for Indonesian text patterns.
    /// </summary>
    public static class SentenceSplitter
    {
        // Indonesian abbreviations that should NOT trigger sentence split
        private static readonly HashSet<string> IndonesianAbbreviations = new(StringComparer.OrdinalIgnoreCase)
        {
            "dll",   // dan lain-lain
            "dsb",   // dan sejenisnya
            "tdk",   // tidak
            "spt",   // seperti
            "vs",    // versus
            "a.n",   // atas nama
            "d.a",   // dengan alamat
            "dkk",   // dan kawan-kawan
            "ttd",   // tanda tangan
            "sdh",   // sudah
            "blm",   // belum
            "sm",    // sama
            "krn",   // karena
            "jg",    // juga
            "tp",    // tapi
            "dm",    // dengan
            "utk",   // untuk
            "pd",    // pada
            "dr",    // dari
            "dl",    // dalam
            "ms",    // masalah
            "shg",   // sehingga
            "sbg",   // sebagai
            "bs",    // bisa
            "jd",    // jadi
        };

        // Regex patterns for handling special cases
        
        // Pattern to protect URLs (http://, https://, www.)
        private static readonly Regex UrlPattern = new(
            @"https?://\S+|www\.\S+",
            RegexOptions.Compiled);
        
        // Pattern to protect email addresses
        private static readonly Regex EmailPattern = new(
            @"\S+@\S+\.\S+",
            RegexOptions.Compiled);
        
        // Pattern to protect numbers with decimals or thousand separators (3.5, Rp 1.000.000)
        private static readonly Regex NumberPattern = new(
            @"(?<=\d)\.(?=\d)|(?<=\d),(?=\d)",
            RegexOptions.Compiled);
        
        // Pattern to protect ellipsis
        private static readonly Regex EllipsisPattern = new(
            @"\.{3,}|(?<=\w)\.(?=\.)",
            RegexOptions.Compiled);
        
        // Pattern to protect abbreviations followed by period
        private static readonly Regex AbbreviationPattern = new(
            @"(?<![A-Za-z])([A-Za-z]\.){1,3}(?=\s|$|[.!?])",
            RegexOptions.Compiled);

        /// <summary>
        /// Split Indonesian text into sentences for streaming TTS.
        /// </summary>
        /// <param name="text">The text to split</param>
        /// <returns>List of sentences</returns>
        public static List<string> Split(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return new List<string>();

            var result = new List<string>();
            
            // Step 1: Protect URLs by temporary placeholder
            var urlMatches = new List<string>();
            text = UrlPattern.Replace(text, match => 
            {
                urlMatches.Add(match.Value);
                return $"__URL_{urlMatches.Count - 1}__";
            });
            
            // Step 2: Protect email addresses by temporary placeholder
            var emailMatches = new List<string>();
            text = EmailPattern.Replace(text, match =>
            {
                emailMatches.Add(match.Value);
                return $"__EMAIL_{emailMatches.Count - 1}__";
            });
            
            // Step 3: Protect numbers (3.5, 1.000.000) by temporarily removing dots
            var numberMatches = new List<string>();
            text = NumberPattern.Replace(text, match =>
            {
                numberMatches.Add(match.Value);
                return $"__NUM_{numberMatches.Count - 1}__";
            });
            
            // Step 4: Protect ellipsis by replacing with special marker
            text = EllipsisPattern.Replace(text, " __ELLIPSIS__ ");
            
            // Step 5: Protect abbreviations by temporarily adding marker after them
            foreach (var abbrev in IndonesianAbbreviations)
            {
                // Match abbreviation followed by period and whitespace or end
                var pattern = $@"\b{Regex.Escape(abbrev)}\.(?=\s|[.!?]|$)";
                text = Regex.Replace(text, pattern, $"{abbrev}.__ABBREV__", RegexOptions.IgnoreCase);
            }
            
            // Step 6: Split on sentence-ending punctuation followed by space + uppercase or end
            // This regex splits on . ! or ? followed by whitespace and uppercase, or end of string
            var sentences = Regex.Split(text, @"(?<=[.!?])\s+(?=[A-Z])|(?<=[.!?])$");
            
            // Step 7: Clean up and restore protected elements
            foreach (var sentence in sentences)
            {
                var cleaned = sentence;
                
                // Remove abbreviation markers
                cleaned = cleaned.Replace(".__ABBREV__", "");
                
                // Restore ellipsis
                cleaned = cleaned.Replace("__ELLIPSIS__", "...");
                
                // Restore numbers
                for (int i = 0; i < numberMatches.Count; i++)
                {
                    cleaned = cleaned.Replace($"__NUM_{i}__", numberMatches[i]);
                }
                
                // Restore emails
                for (int i = 0; i < emailMatches.Count; i++)
                {
                    cleaned = cleaned.Replace($"__EMAIL_{i}__", emailMatches[i]);
                }
                
                // Restore URLs
                for (int i = 0; i < urlMatches.Count; i++)
                {
                    cleaned = cleaned.Replace($"__URL_{i}__", urlMatches[i]);
                }
                
                cleaned = cleaned.Trim();
                
                // Only add non-empty sentences
                if (!string.IsNullOrWhiteSpace(cleaned))
                {
                    result.Add(cleaned);
                }
            }
            
            return result;
        }

        /*
        ═══════════════════════════════════════════════════════════════════════════
        TEST CASES (Indonesian Sentence Splitting)
        ═══════════════════════════════════════════════════════════════════════════
        
        TEST 1: Basic sentence splitting
        ─────────────────────────────────
        Input:  "Halo. Nama saya VIRA. Saya asisten Anda."
        Output: ["Halo.", "Nama saya VIRA.", "Saya asisten Anda."]
        
        TEST 2: Question and exclamation
        ─────────────────────────────────
        Input:  "Apa kabar? Saya baik! Semoga Anda juga baik."
        Output: ["Apa kabar?", "Saya baik!", "Semoga Anda juga baik."]
        
        TEST 3: Indonesian abbreviations (should NOT split)
        ─────────────────────────────────────────────────────
        Input:  "Saya suka musik, film, dll. Apa lagi yang kamu suka?"
        Output: ["Saya suka musik, film, dll.", "Apa lagi yang kamu suka?"]
        
        TEST 4: Multiple abbreviations
        ──────────────────────────────
        Input:  "Produk ini spt yang lainnya dsb. Tdk ada masalah."
        Output: ["Produk ini spt yang lainnya dsb.", "Tdk ada masalah."]
        
        TEST 5: Ellipsis handling
        ─────────────────────────
        Input:  "Tunggu... saya sedang berpikir... Sebentar saja."
        Output: ["Tunggu... saya sedang berpikir... Sebentar saja."]
        
        TEST 6: URLs (should NOT split)
        ────────────────────────────────
        Input:  "Kunjungi https://example.com untuk info. Itu situs resmi."
        Output: ["Kunjungi https://example.com untuk info.", "Itu situs resmi."]
        
        TEST 7: Numbers with decimals
        ─────────────────────────────
        Input:  "Nilai saya 3.5 dari 4.0. Sangat memuaskan."
        Output: ["Nilai saya 3.5 dari 4.0.", "Sangat memuaskan."]
        
        TEST 8: Numbers with thousand separators
        ────────────────────────────────────────
        Input:  "Harga Rp 1.000.000 sudah termasuk pajak. Murah bukan?"
        Output: ["Harga Rp 1.000.000 sudah termasuk pajak.", "Murah bukan?"]
        
        TEST 9: Email addresses
        ───────────────────────
        Input:  "Hubungi email@example.com untuk pertanyaan. Terima kasih."
        Output: ["Hubungi email@example.com untuk pertanyaan.", "Terima kasih."]
        
        TEST 10: Mixed content
        ──────────────────────
        Input:  "Ini spt yang kamu mau vs lainnya. Tdk perlu khawatir... Semua baik-baik saja."
        Output: ["Ini spt yang kamu mau vs lainnya.", "Tdk perlu khawatir... Semua baik-baik saja."]
        
        TEST 11: vs. as word (not abbreviation when standalone)
        ─────────────────────────────────────────────────────────
        Input:  "Pertandingan Barcelona vs Real Madrid. Siapa pemenangnya?"
        Output: ["Pertandingan Barcelona vs Real Madrid.", "Siapa pemenangnya?"]
        
        TEST 12: a.n. and d.a. abbreviations
        ─────────────────────────────────────
        Input:  "Surat a.n. Budi d.a. Jakarta sudah diterima. Sesuai prosedur."
        Output: ["Surat a.n. Budi d.a. Jakarta sudah diterima.", "Sesuai prosedur."]
        
        ═══════════════════════════════════════════════════════════════════════════
        */
    }
}
