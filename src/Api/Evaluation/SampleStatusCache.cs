namespace PaPack.Api.Evaluation;

/// <summary>
/// The verdict each sample fax gets from the rule engine, for the desk's "Other orders" list.
/// Computed once, the first time the list is asked for, with the same engine and judge the desk uses,
/// so the status shown next to a sample is the verdict loading it returns.
/// </summary>
public sealed class SampleStatusCache(ReferralEngine engine, RuleCatalog rules, string samplesPath)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyDictionary<string, string>? _statuses;

    public async Task<IReadOnlyDictionary<string, string>> GetAsync(
        IEnumerable<SampleFax> samples,
        IClinicalJudge judge,
        CancellationToken cancellationToken)
    {
        if (_statuses is not null)
        {
            return _statuses;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_statuses is not null)
            {
                return _statuses;
            }

            var statuses = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var sample in samples)
            {
                var path = Path.Combine(samplesPath, sample.File);
                if (!File.Exists(path))
                {
                    continue;
                }

                var text = await File.ReadAllTextAsync(path, cancellationToken);
                EvaluationTrace trace;
                try
                {
                    trace = await engine.EvaluateAsync(text, rules.Rules, judge, "paste", null, null, cancellationToken);
                }
                catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
                {
                    // The judge could not be reached. Rules alone still give a verdict.
                    trace = await engine.EvaluateAsync(text, rules.Rules, OfflineJudge.Instance, "paste", null, null, cancellationToken);
                }

                statuses[sample.Id] = trace.Verdict;
            }

            _statuses = statuses;
            return statuses;
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed class OfflineJudge : IClinicalJudge
    {
        public static readonly OfflineJudge Instance = new();

        public Task<IReadOnlyDictionary<string, ClinicalJudgment>> JudgeAsync(
            IReadOnlyList<ClinicalQuestion> questions,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, ClinicalJudgment>>(
                questions.ToDictionary(question => question.CriterionId, _ => ClinicalJudgment.NotConfigured));
    }
}
