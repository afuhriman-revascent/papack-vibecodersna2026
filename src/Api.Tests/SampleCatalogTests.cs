using System.Text.Json;
using PaPack.Api.Evaluation;

namespace PaPack.Tests;

public class SampleCatalogTests
{
    private static readonly ReferralEngine Engine = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static IEnumerable<object[]> ExpectedFiles() => LoadExpected().Select(item => new object[] { item.File });

    public static IEnumerable<object[]> TextLayerPdfs() => SamplePdfs.TextLayer.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(ExpectedFiles))]
    public async Task Sample_matches_its_expected_verdict(string file)
    {
        var expected = LoadExpected().Single(item => item.File == file);
        var text = File.ReadAllText(Path.Combine(Root(), "samples", file));
        var rules = new RuleCatalog(Path.Combine(Root(), "rules"));

        var judged = await Engine.EvaluateAsync(text, rules.Rules, new FixedJudge(ClinicalJudgment.Met), "paste", null, null, CancellationToken.None);
        Assert.Equal(expected.RuleId, judged.RuleId);
        Assert.Equal(expected.Verdict, judged.Verdict);
        Assert.Equal(
            expected.NotMet.OrderBy(id => id, StringComparer.Ordinal),
            judged.Criteria.Where(row => row.Status != "met").Select(row => row.CriterionId).OrderBy(id => id, StringComparer.Ordinal));

        var unjudged = await Engine.EvaluateAsync(text, rules.Rules, new FixedJudge(null), "paste", null, null, CancellationToken.None);
        Assert.Equal(expected.VerdictWithoutJudge, unjudged.Verdict);
    }

    [Fact]
    public void Every_sample_fax_has_a_catalog_entry_and_an_expected_verdict()
    {
        var root = Root();
        var catalog = JsonSerializer.Deserialize<List<SampleFax>>(File.ReadAllText(Path.Combine(root, "samples", "catalog.json")), JsonOptions)!;
        var expected = LoadExpected().Select(item => item.File).ToHashSet();
        var faxes = Directory.EnumerateFiles(Path.Combine(root, "samples"), "*.txt").Select(path => Path.GetFileName(path)).ToList();

        Assert.All(catalog, sample => Assert.True(File.Exists(Path.Combine(root, "samples", sample.File)), sample.File));
        Assert.Equal(catalog.Count, catalog.Select(sample => sample.Id).Distinct().Count());
        Assert.All(faxes, fax => Assert.Contains(fax, catalog.Select(sample => sample.File)));
        Assert.All(faxes, fax => Assert.Contains(fax, expected));
        Assert.All(
            catalog.Where(sample => !string.IsNullOrWhiteSpace(sample.Reply)),
            sample => Assert.Contains(catalog, other => other.Id == sample.Reply));
    }

    [Theory]
    [MemberData(nameof(TextLayerPdfs))]
    public void Committed_pdf_matches_its_text_fax(string name)
    {
        var root = Root();
        var text = File.ReadAllText(Path.Combine(root, "samples", $"{name}.txt")).Replace("\r\n", "\n").Trim();
        var pdf = File.ReadAllBytes(Path.Combine(root, "samples", $"{name}.pdf"));

        Assert.Equal(text, PdfPlainText.Read(pdf));
        Assert.Equal(PdfPlainText.Write(text), pdf);
    }

    [Fact]
    public void Scanned_sample_has_no_text_layer()
    {
        var pdf = File.ReadAllBytes(Path.Combine(Root(), "samples", $"{SamplePdfs.NoTextLayer}.pdf"));

        Assert.Null(PdfPlainText.Read(pdf));
    }

    [Fact]
    public async Task Payer_line_picks_the_payer_rule_for_the_same_cpt()
    {
        var rules = new RuleCatalog(Path.Combine(Root(), "rules"));
        var medicare = File.ReadAllText(Path.Combine(Root(), "samples", "rowe-lumbar-medicare.txt"));
        var commercial = string.Join('\n', medicare.Replace("\r\n", "\n").Split('\n').Where(line => !line.StartsWith("Insurance:", StringComparison.Ordinal)));

        var withPayer = await Engine.EvaluateAsync(medicare, rules.Rules, new FixedJudge(ClinicalJudgment.Met), "paste", null, null, CancellationToken.None);
        var withoutPayer = await Engine.EvaluateAsync(commercial, rules.Rules, new FixedJudge(ClinicalJudgment.Met), "paste", null, null, CancellationToken.None);

        Assert.Equal("LOW-BACK-MEDICARE-008", withPayer.RuleId);
        Assert.Equal(Verdicts.AuthRequired, withPayer.Verdict);
        Assert.Equal("LOW-BACK-004", withoutPayer.RuleId);
        Assert.Equal(Verdicts.CannotDetermine, withoutPayer.Verdict);
        Assert.Contains(withoutPayer.Checklist, row => row.CriterionId == "red-flag");
    }

    private static List<ExpectedVerdict> LoadExpected() =>
        JsonSerializer.Deserialize<List<ExpectedVerdict>>(
            File.ReadAllText(Path.Combine(Root(), "src", "Api.Tests", "expected-verdicts.json")), JsonOptions)!;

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

    public sealed class ExpectedVerdict
    {
        public string File { get; set; } = "";
        public string? RuleId { get; set; }
        public string Verdict { get; set; } = "";
        public string VerdictWithoutJudge { get; set; } = "";
        public List<string> NotMet { get; set; } = [];
        public string Note { get; set; } = "";
    }

    // Met stands in for a configured TypeSafe judge. Null answers nothing, like a desk with no TYPESAFE_API_KEY.
    private sealed class FixedJudge(ClinicalJudgment? result) : IClinicalJudge
    {
        public Task<IReadOnlyDictionary<string, ClinicalJudgment>> JudgeAsync(
            IReadOnlyList<ClinicalQuestion> questions,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, ClinicalJudgment>>(
                result is ClinicalJudgment value
                    ? questions.ToDictionary(question => question.CriterionId, _ => value)
                    : new Dictionary<string, ClinicalJudgment>());
    }
}
