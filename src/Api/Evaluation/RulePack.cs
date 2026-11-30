namespace PaPack.Api.Evaluation;

public sealed class RulePack
{
    public string Id { get; set; } = "";
    public string Payer { get; set; } = "";

    // Optional regex matched against the fax text. When several rules share a CPT, a rule whose
    // payer pattern matches wins. A rule without one is the default for its CPTs.
    public string? PayerMatch { get; set; }
    public string Exam { get; set; } = "";
    public string Policy { get; set; } = "";
    public List<string> Cpts { get; set; } = [];
    public RuleCitation Citation { get; set; } = new();
    public string Outcome { get; set; } = "";
    public List<RuleCriterion> Criteria { get; set; } = [];
}

public sealed class RuleCitation
{
    public string Title { get; set; } = "";
    public string Section { get; set; } = "";
    public string Effective { get; set; } = "";
}

public sealed class RuleCriterion
{
    public string Id { get; set; } = "";
    public string Sentence { get; set; } = "";
    public string Missing { get; set; } = "blocking";
    public bool Semantic { get; set; }
    public ExtractSpec Extract { get; set; } = new();
}

public sealed class ExtractSpec
{
    public string Pattern { get; set; } = "";
    public int Group { get; set; } = 1;
    public string? Expect { get; set; }
    public int? Min { get; set; }
}
