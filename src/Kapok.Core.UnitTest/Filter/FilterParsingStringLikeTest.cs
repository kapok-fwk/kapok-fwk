using System.Linq.Expressions;
using Kapok.BusinessLayer;
using Kapok.BusinessLayer.FilterParsing;
using Xunit;

namespace Kapok.Core.UnitTest.Filter;

public class FilterParsingStringLikeTest
{
    [Fact]
    public void LikeTransformationTest()
    {
        Assert.Equal("Hello World!", ExpressionHelper.TransformLikeStringToSqlLike("Hello World!"));
        Assert.Equal("%World!", ExpressionHelper.TransformLikeStringToSqlLike("*World!"));
        Assert.Equal("Hello%", ExpressionHelper.TransformLikeStringToSqlLike("Hello*"));
        Assert.Equal("Hello%!", ExpressionHelper.TransformLikeStringToSqlLike("Hello*!"));
        Assert.Equal("Hello[%]!", ExpressionHelper.TransformLikeStringToSqlLike("Hello%!"));
        Assert.Equal("Hello___", ExpressionHelper.TransformLikeStringToSqlLike("Hello???"));
        Assert.Equal("Hello [[]World[]]!", ExpressionHelper.TransformLikeStringToSqlLike("Hello [World]!"));
    }

    private class TestDestinationObject
    {
#pragma warning disable CS8618
        public string StringProperty { get; set; }
#pragma warning restore CS8618
    }

    private static Expression<Func<TestDestinationObject, bool>> ParseString(string filterString)
    {
        var fep = new FilterExpressionParser(typeof(TestDestinationObject), nameof(TestDestinationObject.StringProperty), filterString);
        return (Expression<Func<TestDestinationObject, bool>>)fep.Parse();
    }

    private static bool Matches(string filterString, string? value) =>
        ParseString(filterString).Compile()(new TestDestinationObject { StringProperty = value! });

    /// <summary>
    /// BC-4 (WP1b, docs/plans/query-remoting-and-filter-model.md): before this PR, Parse()'s wildcard
    /// branch compiled to EF.Functions.Like and this test pinned that exact printed expression shape via
    /// EF Core's Microsoft.EntityFrameworkCore.Infrastructure.ExpressionExtensions.Print() — which
    /// requires an EF Core package reference purely for pretty-printing. Now that Kapok.Core (and this
    /// test project, which only ever needed EF Core transitively through it) has none, this asserts the
    /// same cases behaviourally instead: that Parse() compiles a working predicate, and (explicitly, to
    /// still pin the BC-4 change itself) that a wildcard filter no longer hardcodes EF.Functions.Like.
    /// </summary>
    [Fact]
    public void ParseStringPropertyWithLikeOperationTest()
    {
        // default string match without like operator (*/?)
        Assert.True(Matches("Hello World", "Hello World"));
        Assert.False(Matches("Hello World", "Hello World!"));

        // use '*'
        Assert.True(Matches("Hello*World", "Hello beautiful World"));
        Assert.False(Matches("Hello*World", "Hello beautiful Word"));

        // use '*' part 2
        Assert.True(Matches("Hello*World!", "Hello beautiful World!"));
        Assert.False(Matches("Hello*World!", "Hello beautiful World"));

        // use '?' — each '?' matches exactly one character, so the value must be the same length
        Assert.True(Matches("Hello??? !", "HelloBob !"));
        Assert.False(Matches("Hello??? !", "Hello Bobby !"));

        // use '!' at the beginning to invert the condition
        Assert.False(Matches("!Hello??? !", "HelloBob !"));
        Assert.True(Matches("!Hello??? !", "Hello Bobby !"));

        // skip '%' SQL default like — no '*'/'?' present, so this is a plain equality, not a wildcard match
        Assert.True(Matches("Hello%", "Hello%"));
        Assert.False(Matches("Hello%", "HelloX"));

        // skip '_' SQL default like — same, plain equality
        Assert.True(Matches("Hello___", "Hello___"));
        Assert.False(Matches("Hello___", "HelloXXX"));

        // use '*' part 2, skip %/_ SQL default like — '%'/'_' are literal here, only '*' is a wildcard
        Assert.True(Matches("Hello*World%_!", "Hello beautiful World%_!"));
        Assert.False(Matches("Hello*World%_!", "Hello beautiful WorldX_!"));

        // use '?', skip %/_ SQL default like — same length rule as above
        Assert.True(Matches("Hello??? %_!", "HelloBob %_!"));
        Assert.False(Matches("Hello??? %_!", "HelloBob X_!"));

        // BC-4: the compiled expression calls FilterOperatorMethods.Like, not EF.Functions.Like.
        var wildcardBody = (MethodCallExpression)ParseString("Hello*World").Body;
        Assert.Equal(typeof(FilterOperatorMethods), wildcardBody.Method.DeclaringType);
        Assert.Equal(nameof(FilterOperatorMethods.Like), wildcardBody.Method.Name);
    }
}
