using PaPack.Api.Evaluation;

namespace PaPack.Tests;

public class ReferralEngineTests
{
    private static readonly ReferralEngine Engine = new();

    [Fact]
    public async Task Rowe_fax_has_two_blockers_and_one_unknown()
    {
        var judge = new RecordingJudge { Result = ClinicalJudgment.Met };
        var trace = await Evaluate("samples/rowe-lumbar.txt", judge);

        Assert.Equal(Verdicts.CannotDetermine, trace.Verdict);
        Assert.Equal("LOW-BACK-004", trace.RuleId);
        Assert.Equal(2, trace.Checklist.Count(row => row.Status == "blocking"));
        Assert.Single(trace.Checklist, row => row.Status == "unknown");
        Assert.Contains(trace.Checklist, row => row.Sentence.Contains("conservative care", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(trace.Checklist, row => row.Sentence.Contains("red-flag", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(trace.Checklist, row => row.CriterionId == "neuro-deficit");
        Assert.All(trace.Criteria, row => Assert.Equal("LOW-BACK-004", row.RuleId));
        Assert.Contains(trace.Criteria, row => row.Status == "met" && row.Line is > 0 && row.Quote is not null);
        Assert.Equal(0, judge.Calls);
        Assert.Contains(trace.Decisions, item => item.Kind == "typesafe" && item.Sentence.Contains("was not asked", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rowe_reply_says_the_deficit_is_documented()
    {
        var judge = new RecordingJudge { Result = ClinicalJudgment.Met };
        var trace = await Evaluate("samples/rowe-lumbar-reply.txt", judge);

        Assert.Equal(Verdicts.AuthRequired, trace.Verdict);
        Assert.Contains(
            trace.Decisions,
            item => item.Kind == "typesafe" && item.Sentence.Contains("deficit", StringComparison.OrdinalIgnoreCase) && item.Sentence.Contains("documented", StringComparison.Ordinal));
        Assert.True(judge.Calls > 0);
    }

    [Fact]
    public async Task Medicare_fax_names_its_rule()
    {
        var trace = await Evaluate("samples/rowe-lumbar-medicare.txt", new RecordingJudge());

        Assert.Equal("LOW-BACK-MEDICARE-008", trace.RuleId);
        Assert.Contains(trace.Decisions, item => item.Kind == "rule" && item.Sentence.Contains("LOW-BACK-MEDICARE-008", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Knee_xray_without_valley_health_has_no_rule()
    {
        var rules = new RuleCatalog(Path.Combine(Root(), "rules"));
        var trace = await Engine.EvaluateAsync(
            "Please schedule CPT 73562.\nMember ID: DEMO-1\nFrom: Dr. Rowe",
            rules.Rules,
            new RecordingJudge(),
            "paste",
            null,
            null,
            CancellationToken.None);

        Assert.Null(trace.RuleId);
        Assert.Contains(trace.Decisions, item => item.Sentence == "No rule is on file.");
    }

    [Fact]
    public void Missing_span_stays_unknown_when_a_model_says_met()
    {
        var criterion = new RuleCriterion
        {
            Id = "neuro-deficit",
            Missing = "unknown",
            Semantic = true,
            Sentence = "Whether a progressive neurologic deficit is present.",
        };

        var status = ReferralEngine.StatusFor(null, criterion, ClinicalJudgment.Met);

        Assert.Equal("unknown", status);
    }

    [Fact]
    public async Task Screening_mammography_is_auth_not_required()
    {
        var judge = new RecordingJudge();
        var trace = await Evaluate("samples/screening-mammo.txt", judge);

        Assert.Equal(Verdicts.AuthNotRequired, trace.Verdict);
        Assert.Equal("SCREEN-MAMMO-002", trace.RuleId);
        Assert.Empty(trace.Checklist);
        Assert.All(trace.Criteria, row => Assert.Equal("met", row.Status));
        Assert.Equal(0, judge.Calls);
    }

    [Fact]
    public async Task Ct_head_with_an_acute_indication_is_auth_required()
    {
        var trace = await Evaluate("samples/ct-head.txt", new RecordingJudge());

        Assert.Equal(Verdicts.AuthRequired, trace.Verdict);
        Assert.Equal("CT-HEAD-003", trace.RuleId);
        Assert.Empty(trace.Checklist);
    }

    [Fact]
    public async Task Unknown_cpt_has_no_rule_on_file()
    {
        var rules = new RuleCatalog(Path.Combine(Root(), "rules"));
        var trace = await Engine.EvaluateAsync(
            "Please schedule CPT 99999.\nMember ID: DEMO-1\nFrom: Dr. Rowe",
            rules.Rules,
            new RecordingJudge(),
            "paste",
            null,
            null,
            CancellationToken.None);

        Assert.Equal(Verdicts.CannotDetermine, trace.Verdict);
        Assert.Equal("No rule is on file.", trace.Detail);
        Assert.Null(trace.RuleId);
    }

    [Fact]
    public void Pdf_round_trip_keeps_the_rowe_fax()
    {
        var text = File.ReadAllText(Path.Combine(Root(), "samples", "rowe-lumbar.txt")).Replace("\r\n", "\n").Trim();
        var read = PdfPlainText.Read(PdfPlainText.Write(text));

        Assert.Equal(text, read);
    }

    private static async Task<EvaluationTrace> Evaluate(string sample, IClinicalJudge judge)
    {
        var root = Root();
        var rules = new RuleCatalog(Path.Combine(root, "rules"));
        var text = File.ReadAllText(Path.Combine(root, sample));
        return await Engine.EvaluateAsync(text, rules.Rules, judge, "paste", null, null, CancellationToken.None);
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "rules", "low-back-004.json")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Repository root was not found.");
    }

    private sealed class RecordingJudge : IClinicalJudge
    {
        public int Calls { get; private set; }
        public ClinicalJudgment Result { get; init; } = ClinicalJudgment.Met;

        public Task<IReadOnlyDictionary<string, ClinicalJudgment>> JudgeAsync(
            IReadOnlyList<ClinicalQuestion> questions,
            CancellationToken cancellationToken)
        {
            Calls += questions.Count;
            return Task.FromResult<IReadOnlyDictionary<string, ClinicalJudgment>>(
                questions.ToDictionary(question => question.CriterionId, _ => Result));
        }
    }
}
