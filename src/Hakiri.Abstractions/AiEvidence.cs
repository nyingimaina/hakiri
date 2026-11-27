namespace Hakiri.Ai;

/// <summary>How much a piece of evidence can be trusted. Repository and external content is never trusted.</summary>
public enum AiTrust
{
    SystemFact,
    UserProvided,
    UntrustedRepositoryFile,
    UntrustedExternal,
}

/// <summary>One labelled piece of context. The consumer decides what to include; the library only carries it.</summary>
public sealed record AiEvidence(
    string Label,
    string Content,
    AiTrust Trust = AiTrust.UntrustedRepositoryFile,
    string? Source = null,
    string? Hash = null);
