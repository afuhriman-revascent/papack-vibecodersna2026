using System.Text;
using System.Text.RegularExpressions;

namespace PaPack.Api.Evaluation;

public static class PdfPlainText
{
    public static string? Read(byte[] pdf)
    {
        var latin = Encoding.Latin1.GetString(pdf);
        if (!latin.Contains("%PDF", StringComparison.Ordinal))
        {
            return null;
        }

        var lines = new List<string>();
        foreach (Match match in Regex.Matches(latin, @"\((?:\\.|[^\\)])*\)\s*Tj"))
        {
            var open = match.Value.IndexOf('(');
            var close = match.Value.LastIndexOf(')');
            if (open < 0 || close <= open)
            {
                continue;
            }

            lines.Add(Unescape(match.Value[(open + 1)..close]));
        }

        var text = string.Join('\n', lines).Trim();
        return text.Length == 0 ? null : text;
    }

    public static byte[] Write(string text)
    {
        var commands = new StringBuilder();
        commands.Append("BT /F1 11 Tf\n");
        var y = 740;
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            commands.Append("1 0 0 1 54 ").Append(y).Append(" Tm (").Append(Escape(line)).Append(") Tj\n");
            y -= 16;
        }

        commands.Append("ET\n");
        var stream = commands.ToString();
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {Encoding.ASCII.GetByteCount(stream)} >>\nstream\n{stream}endstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };

        var builder = new StringBuilder();
        builder.Append("%PDF-1.4\n");
        var offsets = new List<int> { 0 };
        for (var index = 0; index < objects.Length; index++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(builder.ToString()));
            builder.Append(index + 1).Append(" 0 obj\n").Append(objects[index]).Append("\nendobj\n");
        }

        var xref = Encoding.ASCII.GetByteCount(builder.ToString());
        builder.Append("xref\n0 ").Append(objects.Length + 1).Append("\n");
        builder.Append("0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1))
        {
            builder.Append(offset.ToString("D10")).Append(" 00000 n \n");
        }

        builder.Append("trailer << /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n");
        builder.Append(xref).Append("\n%%EOF");
        return Encoding.ASCII.GetBytes(builder.ToString());
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

    private static string Unescape(string value) =>
        value.Replace("\\(", "(").Replace("\\)", ")").Replace("\\\\", "\\");
}
