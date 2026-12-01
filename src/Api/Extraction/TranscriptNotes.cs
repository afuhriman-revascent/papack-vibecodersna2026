using System.Text.RegularExpressions;
using PaPack.Api.Evaluation;

namespace PaPack.Api.Extraction;

/// <summary>
/// Checks a machine transcript for values that look misread. Findings are reported as decisions
/// for a person to confirm. Nothing in the transcript is changed.
/// </summary>
public static class TranscriptNotes
{
    public const string Unreadable = "[unreadable]";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);
    private static readonly Regex Npi = new(@"(?i)\bNPI\s*#?\s*:?[ \t]*([0-9][0-9 \t-]{8,14}[0-9])", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Cpt = new(@"(?i)\bCPT\s*#?\s*:?[ \t]*([0-9A-Z]{4,6})\b", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Icd = new(@"(?i)\bICD-?10(?:-CM)?\s*:?[ \t]*([A-Z0-9][A-Z0-9.]{2,8})", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex IcdShape = new(@"^[A-Z][0-9][0-9A-Z](\.[0-9A-Z]{1,4})?$", RegexOptions.CultureInvariant, Limit);

    public static IReadOnlyList<Decision> For(string text, string? engine = TextExtractor.Gemini, string? note = null)
    {
        var notes = new List<Decision>
        {
            engine == TextExtractor.Tesseract
                ? new("transcript", "Local OCR (Tesseract) read this text from a scan. OCR can confuse O and 0 or l and 1. Check key values against the original.")
                : new("transcript", "Gemini transcribed this text from a scan. Check key values against the original."),
        };

        if (!string.IsNullOrWhiteSpace(note))
        {
            notes.Add(new("transcript", note.Trim()));
        }

        var unreadable = Regex.Matches(text, Regex.Escape(Unreadable), RegexOptions.CultureInvariant, Limit).Count;
        if (unreadable > 0)
        {
            notes.Add(new("transcript", $"{unreadable} part{(unreadable == 1 ? " was" : "s were")} unreadable on the scan."));
        }

        foreach (Match match in Npi.Matches(text))
        {
            var digits = new string(match.Groups[1].Value.Where(char.IsDigit).ToArray());
            if (digits.Length == 10 && !NpiCheckDigitIsValid(digits))
            {
                notes.Add(new("transcript", $"NPI {digits} fails its check digit. It may be misread. Confirm it with the office."));
            }
        }

        foreach (Match match in Cpt.Matches(text))
        {
            var value = match.Groups[1].Value;
            if (!value.Any(char.IsDigit))
            {
                continue; // a word such as "code", not a misread value
            }

            if (!(value.Length == 5 && value.All(char.IsDigit)))
            {
                notes.Add(new("transcript", $"CPT {value} is not five digits. It may be misread."));
            }
        }

        foreach (Match match in Icd.Matches(text))
        {
            var value = match.Groups[1].Value.TrimEnd('.');
            if (!value.Any(char.IsDigit))
            {
                continue;
            }

            if (!IcdShape.IsMatch(value.ToUpperInvariant()))
            {
                notes.Add(new("transcript", $"ICD-10 {value} does not have the shape of an ICD-10-CM code. It may be misread."));
            }
        }

        return notes;
    }

    public static bool OnlyUnreadable(string text) =>
        text.Replace(Unreadable, "", StringComparison.OrdinalIgnoreCase).Trim().Length == 0;

    /// <summary>Luhn check over the 80840 prefix, as the NPI standard defines.</summary>
    public static bool NpiCheckDigitIsValid(string npi)
    {
        if (npi.Length != 10 || !npi.All(char.IsDigit))
        {
            return false;
        }

        var digits = "80840" + npi[..9];
        var sum = 0;
        for (var index = 0; index < digits.Length; index++)
        {
            var digit = digits[digits.Length - 1 - index] - '0';
            if (index % 2 == 0)
            {
                digit *= 2;
                if (digit > 9)
                {
                    digit -= 9;
                }
            }

            sum += digit;
        }

        return (10 - sum % 10) % 10 == npi[9] - '0';
    }
}
