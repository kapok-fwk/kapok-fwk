using System.Linq.Expressions;
using Kapok.BusinessLayer;
using Microsoft.EntityFrameworkCore.Query;

namespace Kapok.Data.EntityFrameworkCore;

/// <summary>
/// Filter expressions are compiled against <see cref="InMemoryFilterOperatorProvider"/>, i.e. calls to
/// <see cref="FilterOperatorMethods"/>, which have no SQL translation of their own. This retargets them to
/// <see cref="EfCoreFilterOperatorProvider"/> just before EF Core translates a query, so it does not
/// matter who applied the filter: <c>EntityService&lt;T&gt;</c>, a <c>DataSetView</c> adding its own
/// <c>Where()</c>, or application code.
/// </summary>
internal sealed class FilterOperatorQueryPreprocessorFactory : IQueryTranslationPreprocessorFactory
{
    private readonly QueryTranslationPreprocessorDependencies _dependencies;
    private readonly RelationalQueryTranslationPreprocessorDependencies _relationalDependencies;

    public FilterOperatorQueryPreprocessorFactory(
        QueryTranslationPreprocessorDependencies dependencies,
        RelationalQueryTranslationPreprocessorDependencies relationalDependencies)
    {
        _dependencies = dependencies;
        _relationalDependencies = relationalDependencies;
    }

    public QueryTranslationPreprocessor Create(QueryCompilationContext queryCompilationContext) =>
        new Preprocessor(_dependencies, _relationalDependencies, queryCompilationContext);

    private sealed class Preprocessor : RelationalQueryTranslationPreprocessor
    {
        public Preprocessor(
            QueryTranslationPreprocessorDependencies dependencies,
            RelationalQueryTranslationPreprocessorDependencies relationalDependencies,
            QueryCompilationContext queryCompilationContext)
            : base(dependencies, relationalDependencies, queryCompilationContext)
        {
        }

        public override Expression Process(Expression query) =>
            base.Process(FilterOperatorExpressionRewriter.Rewrite(query, EfCoreFilterOperatorProvider.Instance));
    }
}
