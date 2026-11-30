using System.Text.RegularExpressions;

namespace PaPack.Api.Evaluation;

public sealed class ReferralEngine
{
    private static readonly Regex CptPattern = new(@"(?i)\bCPT\s*#?\s*(\d{5})\b", RegexOptions.Compiled);

    public async Task<EvaluationTrace> EvaluateAsync(
        string text,
        IReadOnlyList<LoadedRule> rules,
        IClinicalJudge judge,
        string source,
        string? officeName,
        string? patientId,
        CancellationToken cancellationToken)
    {
        var cpt = CptPattern.Match(text);
        var rule = cpt.Success ? Select(text, cpt.Groups[1].Value, rules) : null;

        if (rule is null)
        {
            return new EvaluationTrace
            {
                Verdict = Verdicts.CannotDetermine,
                Detail = "No rule is on file.",
                Source = source,
                OfficeName = officeName,
                PatientId = patientId,
                ArrivedAt = source == "print" ? DateTimeOffset.UtcNow : null,
                Text = text,
                Criteria = [],
            };
        }

        var questions = new List<ClinicalQuestion>();
        var spans = new Dictionary<string, TextSpan?>();
        foreach (var criterion in rule.Pack.Criteria)
        {
            var span = Find(text, criterion.Extract);
            spans[criterion.Id] = span;
            if (span is not null && criterion.Semantic)
            {
                questions.Add(new ClinicalQuestion(criterion.Id, criterion.Sentence, span.Quote));
            }
        }

        var judgments = questions.Count == 0
            ? new Dictionary<string, ClinicalJudgment>()
            : await judge.JudgeAsync(questions, cancellationToken);

        var rows = rule.Pack.Criteria.Select(criterion =>
        {
            var span = spans[criterion.Id];
            ClinicalJudgment? judgment = judgments.TryGetValue(criterion.Id, out var found) ? found : null;
            var status = StatusFor(span, criterion, judgment);
            return new CriterionRow(
                rule.Pack.Id,
                rule.Pack.Citation.Title,
                rule.Pack.Citation.Section,
                rule.Pack.Citation.Effective,
                criterion.Id,
                criterion.Sentence,
                status,
                span?.Quote,
                span?.Line);
        }).ToList();

        var complete = rows.All(row => row.Status == "met");
        string verdict;
        string detail;
        if (!complete)
        {
            verdict = Verdicts.CannotDetermine;
            detail = $"The packet is incomplete. {rule.Pack.Id} is cited below.";
        }
        else if (rule.Pack.Outcome == "auth-not-required")
        {
            verdict = Verdicts.AuthNotRequired;
            detail = $"Every exemption line in {rule.Pack.Id} is cited.";
        }
        else
        {
            verdict = Verdicts.AuthRequired;
            detail = $"Every line in {rule.Pack.Id} is cited.";
        }

        return new EvaluationTrace
        {
            Verdict = verdict,
            Detail = detail,
            RuleId = rule.Pack.Id,
            Exam = rule.Pack.Exam,
            Source = source,
            OfficeName = officeName,
            PatientId = patientId,
            ArrivedAt = source == "print" ? DateTimeOffset.UtcNow : null,
            Text = text,
            Criteria = rows,
        };
    }

    public static string StatusFor(TextSpan? span, RuleCriterion criterion, ClinicalJudgment? judgment)
    {
        if (span is null)
        {
            return criterion.Missing;
        }

        if (!string.IsNullOrEmpty(criterion.Extract.Expect)
            && !string.Equals(span.Value, criterion.Extract.Expect, StringComparison.OrdinalIgnoreCase))
        {
            return "not met";
        }

        if (criterion.Extract.Min is int min && (!int.TryParse(span.Value, out var number) || number < min))
        {
            return "not met";
        }

        if (!criterion.Semantic)
        {
            return "met";
        }

        return judgment switch
        {
            ClinicalJudgment.Met => "met",
            ClinicalJudgment.NotMet => "not met",
            ClinicalJudgment.NeedsReview => "needs review",
            _ => "not configured",
        };
    }

    public static LoadedRule? Select(string text, string cpt, IReadOnlyList<LoadedRule> rules)
    {
        var candidates = rules.Where(item => item.Pack.Cpts.Contains(cpt)).ToList();
        return candidates.FirstOrDefault(item =>
                   !string.IsNullOrWhiteSpace(item.Pack.PayerMatch)
                   && Regex.IsMatch(text, item.Pack.PayerMatch, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
               ?? candidates.FirstOrDefault(item => string.IsNullOrWhiteSpace(item.Pack.PayerMatch));
    }

    private static TextSpan? Find(string text, ExtractSpec extract)
    {
        if (string.IsNullOrWhiteSpace(extract.Pattern))
        {
            return null;
        }

        var match = Regex.Match(text, extract.Pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        if (!match.Success)
        {
            return null;
        }

        var group = match.Groups[Math.Clamp(extract.Group, 0, match.Groups.Count - 1)];
        var lineBreak = group.Index == 0 ? -1 : text.LastIndexOf('\n', group.Index);
        var end = text.IndexOf('\n', group.Index);
        if (end < 0)
        {
            end = text.Length;
        }

        var quote = text[(lineBreak + 1)..end].Trim();
        var line = text[..group.Index].Count(character => character == '\n') + 1;
        return new TextSpan(quote, line, group.Value.Trim());
    }
}
