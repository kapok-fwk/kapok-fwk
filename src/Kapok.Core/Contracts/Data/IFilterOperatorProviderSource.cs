namespace Kapok.Data;

/// <summary>
/// Optionally implemented by a repository to declare which <see cref="Kapok.BusinessLayer.IFilterOperatorProvider"/>
/// the string-matching operators in a filter compiled against it must target.
///
/// This is resolved per repository rather than per <c>IDataDomain</c> because virtual entities always
/// run against <c>InMemoryRepository&lt;T&gt;</c> regardless of which concrete <c>IDataDomain</c> is
/// active (<c>DataDomainScope.GetRepository&lt;T&gt;</c> special-cases them) — an EF-Core-backed
/// application can have both EF-backed and virtual entities in the same process, so a single
/// process-wide default provider would be wrong for one of them.
/// </summary>
public interface IFilterOperatorProviderSource
{
    Kapok.BusinessLayer.IFilterOperatorProvider FilterOperatorProvider { get; }
}
