namespace PaPack.Api.Evaluation;

public enum ClinicalJudgment
{
    Met,
    NotMet,
    NeedsReview,
    NotConfigured,
}

public sealed record ClinicalQuestion(string CriterionId, string Sentence, string Quote);

public interface IClinicalJudge
{
    Task<IReadOnlyDictionary<string, ClinicalJudgment>> JudgeAsync(
        IReadOnlyList<ClinicalQuestion> questions,
        CancellationToken cancellationToken);
}

public sealed class SkipJudge : IClinicalJudge
{
    public Task<IReadOnlyDictionary<string, ClinicalJudgment>> JudgeAsync(
        IReadOnlyList<ClinicalQuestion> questions,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, ClinicalJudgment>>(
            new Dictionary<string, ClinicalJudgment>());
}
