namespace EventFlow.Domain.Common;

/// <summary>
/// Records that are evidence (audit entries, inventory ledger rows): once saved they are never
/// changed or deleted. A save interceptor enforces this.
/// </summary>
public interface IAppendOnly;
