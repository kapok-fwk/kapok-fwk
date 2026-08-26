using System.Linq.Expressions;
using System.Reflection;
using System.Text;

namespace Kapok.BusinessLayer.FilterParsing;

internal class ExpressionHelper : IExpressionHelper
{
    public Expression GenerateAdd(Expression left, Expression right)
    {
        return Expression.Add(left, right);
    }

    public Expression GenerateStringConcat(Expression left, Expression right)
    {
        return GenerateStaticMethodCall("Concat", left, right);
    }

    public Expression GenerateSubtract(Expression left, Expression right)
    {
        return Expression.Subtract(left, right);
    }

    /// <summary>
    /// Translates Kapok's own wildcard convention (<c>*</c> = any sequence, <c>?</c> = any single
    /// character) into a T-SQL style LIKE pattern (<c>%</c>/<c>_</c>, with <c>[%]</c>/<c>[_]</c>/
    /// <c>[[]</c>/<c>[]]</c> escaping literal occurrences of those characters, or of a literal
    /// <c>*</c>/<c>?</c> in the original text). Kept here — and tested directly by
    /// <c>FilterParsingStringLikeTest.LikeTransformationTest</c> — even though nothing in
    /// <c>Kapok.Core</c> calls it in production anymore after WP1b: it documents the escaping convention
    /// <c>EfCoreFilterOperatorProvider</c> (in <c>Kapok.Data.EntityFrameworkCore</c>, which cannot
    /// reference this internal method) duplicates for the same purpose.
    /// </summary>
    internal static string? TransformLikeStringToSqlLike(string? likeString)
    {
        if (likeString == null)
            return null;

        if (likeString == string.Empty)
            return null;

        var sqlLikeString = new StringBuilder();

        int pos = 0;
        while(pos < likeString.Length)
        {
            char c = likeString[pos++];

            if (c == '[')
            {
                sqlLikeString.Append("[[]");
            }
            else if (c == ']')
            {
                sqlLikeString.Append("[]]");
            }
            else if (c == '%')
            {
                sqlLikeString.Append("[%]");
            }
            else if (c == '_')
            {
                sqlLikeString.Append("[_]");
            }
            else if (c == '*')
            {
                sqlLikeString.Append('%');
            }
            else if (c == '?')
            {
                sqlLikeString.Append("_");
            }
            else
            {
                sqlLikeString.Append(c);
            }
        }

        return sqlLikeString.ToString();
    }

    private MethodInfo GetStaticMethod(string methodName, Expression left, Expression right)
    {
        var methodInfo = left.Type.GetMethod(methodName, new[] { left.Type, right.Type });
        if (methodInfo == null)
        {
            methodInfo = right.Type.GetMethod(methodName, new[] { left.Type, right.Type });
        }

        if (methodInfo == null)
            throw new Exception("Could not find static method either from left nor from right");

        return methodInfo;
    }

    private Expression GenerateStaticMethodCall(string methodName, Expression left, Expression right)
    {
        return Expression.Call(null, GetStaticMethod(methodName, left, right), new[] { left, right });
    }
}
