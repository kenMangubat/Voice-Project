namespace Clarity.Speech;

/// <summary>
/// Week 2-3 Speech module boundary (VAD, ASR, Phoneme CTC, BisTaglish Guard).
/// Reserved clean interfaces so Clarity.App and Clarity.Core maintain strict module separation from Week 1.
/// </summary>
public interface ISpeechPipelineStatus
{
    bool IsLoaded { get; }
    string StatusSummary { get; }
}

public sealed class Week1SpeechStatus : ISpeechPipelineStatus
{
    public bool IsLoaded => false;
    public string StatusSummary => "Speech & Pronunciation models activate in Week 2 (Training Studio) and Week 3 (Pronunciation Practice).";
}
