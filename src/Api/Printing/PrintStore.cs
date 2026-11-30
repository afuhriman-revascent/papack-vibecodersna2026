using System.Text;
using PaPack.Api.Evaluation;

namespace PaPack.Api.Printing;

public sealed class PrintStore
{
    private readonly string _directory;
    private readonly Lock _gate = new();
    private readonly List<StoredDelivery> _deliveries = [];

    public PrintStore(string dataDirectory)
    {
        _directory = Path.Combine(dataDirectory, "prints");
        Directory.CreateDirectory(_directory);
    }

    public string Save(string kind, EvaluationTrace trace)
    {
        var html = Render(kind, trace);
        var name = $"{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{kind}.html";
        File.WriteAllText(Path.Combine(_directory, name), html);
        return html;
    }

    public void Remember(EvaluationTrace trace)
    {
        lock (_gate)
        {
            _deliveries.Insert(0, new StoredDelivery(Guid.NewGuid().ToString("n"), trace));
            if (_deliveries.Count > 20)
            {
                _deliveries.RemoveAt(_deliveries.Count - 1);
            }
        }
    }

    public IReadOnlyList<StoredDelivery> Recent()
    {
        lock (_gate)
        {
            return _deliveries.ToList();
        }
    }

    public static string Render(string kind, EvaluationTrace trace)
    {
        var title = kind == "gap" ? "Gap request" : "Prior authorization packet";
        var body = new StringBuilder();
        body.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>")
            .Append(title)
            .Append("</title></head><body>");
        body.Append("<h1>").Append(title).Append("</h1>");
        body.Append("<p>").Append(Encode(trace.Verdict)).Append(". ").Append(Encode(trace.Detail)).Append("</p>");
        if (kind == "gap")
        {
            body.Append("<p>To: Dr. Rowe's office</p><ol>");
            foreach (var item in trace.Checklist)
            {
                body.Append("<li><strong>").Append(Encode(item.Status)).Append("</strong> ")
                    .Append(Encode(item.Sentence)).Append(" (").Append(Encode(item.RuleId)).Append(")</li>");
            }

            body.Append("</ol>");
        }
        else
        {
            body.Append("<h2>Criteria</h2><ol>");
            foreach (var item in trace.Criteria)
            {
                body.Append("<li>").Append(Encode(item.RuleId)).Append(" ").Append(Encode(item.Sentence))
                    .Append(" — ").Append(Encode(item.Status));
                if (item.Line is int line)
                {
                    body.Append(" line ").Append(line).Append(": ").Append(Encode(item.Quote));
                }

                body.Append("</li>");
            }

            body.Append("</ol><h2>Fax</h2><pre>").Append(Encode(trace.Text)).Append("</pre>");
        }

        body.Append("</body></html>");
        return body.ToString();
    }

    private static string Encode(string? value) => System.Net.WebUtility.HtmlEncode(value ?? "");
}

public sealed record StoredDelivery(string Id, EvaluationTrace Trace);
