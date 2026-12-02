namespace PaPack.Api.Evaluation;

public static class Verdicts
{
    public const string AuthRequired = "Auth required";
    public const string AuthNotRequired = "Auth not required";
    public const string CannotDetermine = "Cannot determine";
}

public sealed record TextSpan(string Quote, int Line, string Value);

public sealed record CriterionRow(
    string RuleId,
    string Policy,
    string Section,
    string Effective,
    string CriterionId,
    string Sentence,
    string Status,
    string? Quote,
    int? Line);

public sealed record Decision(string Kind, string Sentence);

public sealed class EvaluationTrace
{
    public required string Verdict { get; init; }
    public required string Detail { get; init; }
    public string? RuleId { get; init; }
    public string? Exam { get; init; }

    // The rule's outcome when every line is met: "auth-required" or "auth-not-required".
    // The desk uses it to show the verdict after staff override the last open line.
    public string? Outcome { get; init; }
    public string Source { get; init; } = "paste";
    public string? OfficeName { get; init; }
    public DateTimeOffset? ArrivedAt { get; init; }
    public string? PatientId { get; init; }
    public required string Text { get; init; }
    public required IReadOnlyList<CriterionRow> Criteria { get; init; }
    public IReadOnlyList<Decision> Decisions { get; init; } = [];

    public IReadOnlyList<CriterionRow> Checklist =>
        Criteria.Where(row => row.Status is "blocking" or "unknown" or "not found" or "not met" or "needs review" or "not configured").ToList();
}
